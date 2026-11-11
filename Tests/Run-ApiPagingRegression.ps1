$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName System.Net.Http
$root = Split-Path $PSScriptRoot
$bin = Join-Path $root 'bin\Release'
[void][Reflection.Assembly]::LoadFrom((Join-Path $bin 'Newtonsoft.Json.dll'))
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $bin 'uYouWin.exe'))
Add-Type -ReferencedAssemblies System.Net.Http -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
public sealed class PagingTestHandler : HttpMessageHandler
{
    public readonly Queue<string> Responses = new Queue<string>();
    public readonly List<string> Requests = new List<string>();
    public readonly TaskCompletionSource<HttpResponseMessage> LateSuccess = new TaskCompletionSource<HttpResponseMessage>();
    public readonly TaskCompletionSource<HttpResponseMessage> LateFailure = new TaskCompletionSource<HttpResponseMessage>();
    public readonly TaskCompletionSource<HttpResponseMessage> LateCanceled = new TaskCompletionSource<HttpResponseMessage>();
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Requests.Add(request.RequestUri.AbsoluteUri);
        // These requests intentionally ignore cancellation so the view model must reject stale completions.
        if (request.RequestUri.ToString().Contains("videoCategoryId=late-success")) return LateSuccess.Task;
        if (request.RequestUri.ToString().Contains("videoCategoryId=late-failure")) return LateFailure.Task;
        if (request.RequestUri.ToString().Contains("videoCategoryId=late-canceled")) return LateCanceled.Task;
        token.ThrowIfCancellationRequested();
        if (Responses.Count == 0) throw new InvalidOperationException("Unexpected API request");
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Responses.Dequeue()) });
    }
}
'@
function Assert($condition, [string]$message) {
    if (!$condition) { throw ('FAIL: ' + $message) }
    Write-Output ('PASS: ' + $message)
}
function WaitForRequest([string]$needle) {
    $deadline = [DateTime]::UtcNow.AddSeconds(5)
    while ($true) {
        foreach ($uri in $handler.Requests) { if ($uri.Contains($needle)) { return } }
        if ([DateTime]::UtcNow -gt $deadline) { throw ('Timed out waiting for request containing ' + $needle) }
        [Threading.Thread]::Sleep(10)
    }
}
function New-Instance([string]$name) { return [Activator]::CreateInstance($assembly.GetType($name, $true), $true) }
$temp = Join-Path ([IO.Path]::GetTempPath()) ('uYouWin-api-tests-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($temp)
$dataField = $assembly.GetType('uYouWin.Services.Storage.DataPathProvider').GetField('_dataDirectory', [Reflection.BindingFlags]'NonPublic,Static')
$data = Join-Path $temp 'Data'
[void][IO.Directory]::CreateDirectory($data)
$dataField.SetValue($null, $data)
$handler = New-Object PagingTestHandler
$http = [Net.Http.HttpClient]::new($handler)
try {
    $settings = New-Instance 'uYouWin.Models.YouTubeApiSettings'
    $settings.ApiKey = 'test-only'
    $settings.BaseUrl = 'https://example.invalid/youtube/v3/'
    $clientType = $assembly.GetType('uYouWin.Services.YouTube.YouTubeApiClient')
    $client = $clientType.GetConstructors()[0].Invoke([object[]]@($http, $settings, $true))
    $serviceType = $assembly.GetType('uYouWin.Services.YouTube.YouTubeApiService')
    $service = $serviceType.GetConstructors()[0].Invoke([object[]]@($client))
    $appType = $assembly.GetType('uYouWin.App')
    $appType.GetProperty('YouTubeApiService', [Reflection.BindingFlags]'NonPublic,Static').SetValue($null, $service)
    $appType.GetProperty('LibraryService', [Reflection.BindingFlags]'NonPublic,Static').SetValue($null, (New-Instance 'uYouWin.Services.Library.LibraryService'))
    [IO.File]::WriteAllText((Join-Path $data 'app-preferences.json'), '{"RecommendationRegion":"GB"}')
    $handler.Responses.Enqueue('{"nextPageToken":"POPULAR-2","items":[{"id":"aBcDeFgHiJk","snippet":{"title":"Popular one"},"contentDetails":{"duration":"PT2M"}}]}')
    $handler.Responses.Enqueue('{"items":[{"id":"aBcDeFgHiJk","snippet":{"title":"Popular one"}},{"id":"abcdefghijk","snippet":{"title":"Popular two"}}]}')
    $homeViewModel = New-Instance 'uYouWin.ViewModels.HomePageViewModel'
    $homeViewModel.LoadRecommendationsAsync().GetAwaiter().GetResult()
    Assert ($homeViewModel.Videos.Count -eq 1 -and $homeViewModel.HasMoreResults) 'Recommendations preserve the next-page token'
    $homeViewModel.LoadMoreAsync().GetAwaiter().GetResult()
    Assert ($homeViewModel.Videos.Count -eq 2 -and !$homeViewModel.HasMoreResults) 'Recommendation pages append without duplicates and stop at the end'
    Assert ($handler.Requests[1].Contains('/videos?') -and $handler.Requests[1].Contains('chart=mostPopular') -and $handler.Requests[1].Contains('pageToken=POPULAR-2')) 'Recommendation load-more uses videos.list rather than search'
    Assert ($handler.Requests[0].Contains('regionCode=GB') -and $handler.Requests[1].Contains('regionCode=GB')) 'Recommendation paging preserves the region'
    Assert ($homeViewModel.HeaderText -eq 'Recommendations') 'Recommendation paging retains its heading'
    $count = $handler.Requests.Count
    $homeViewModel.LoadMoreAsync().GetAwaiter().GetResult()
    Assert ($handler.Requests.Count -eq $count) 'Exhausted recommendations do not request another page'

    $handler.Responses.Enqueue('{"nextPageToken":"SEARCH-2","items":[{"id":{"videoId":"12345678901"},"snippet":{"title":"Search one"}}]}')
    $handler.Responses.Enqueue('{"items":[{"id":"12345678901","contentDetails":{"duration":"PT1M"}}]}')
    $handler.Responses.Enqueue('{"items":[{"id":{"videoId":"12345678902"},"snippet":{"title":"Search two"}}]}')
    $handler.Responses.Enqueue('{"items":[{"id":"12345678902","contentDetails":{"duration":"PT1M"}}]}')
    $homeViewModel.SearchAsync('sample query').GetAwaiter().GetResult()
    $homeViewModel.LoadMoreAsync().GetAwaiter().GetResult()
    Assert ($homeViewModel.Videos.Count -eq 2 -and $homeViewModel.HeaderText -eq 'Search results' -and !$homeViewModel.HasMoreResults) 'Search still replaces recommendations and pages correctly'
    Assert ($handler.Requests[4].Contains('/search?') -and $handler.Requests[4].Contains('pageToken=SEARCH-2')) 'Search continuation uses the search endpoint'

    $handler.Responses.Enqueue('{"items":[{"snippet":{"title":"Example channel","description":"About this channel","customUrl":"@example","country":"GB","publishedAt":"2020-01-02T00:00:00Z"},"statistics":{"subscriberCount":"12300","videoCount":"40","viewCount":"456000","hiddenSubscriberCount":false},"contentDetails":{"relatedPlaylists":{"uploads":"UUexample"}}}]}')
    $token = [Threading.CancellationToken]::None
    $channel = $service.GetChannelAsync('UCexample', $token).GetAwaiter().GetResult()
    Assert ($channel.SubscriberCount -eq 12300 -and $channel.VideoCount -eq 40 -and $channel.ViewCount -eq 456000) 'Channel statistics parse public API counts'
    Assert ($channel.Country -eq 'GB' -and $channel.CustomUrl -eq '@example' -and $channel.PublishedAt.Year -eq 2020) 'Channel About metadata is available'
    Assert ($channel.UploadsPlaylistId -eq 'UUexample') 'Channel uploads playlist is retained'
    $handler.Responses.Enqueue('{"nextPageToken":"UPLOADS-2","items":[{"snippet":{"title":"Upload","resourceId":{"videoId":"aBcDeFgHiJk"},"videoOwnerChannelId":"UCexample","videoOwnerChannelTitle":"Example channel"}}]}')
    $handler.Responses.Enqueue('{"items":[{"id":"aBcDeFgHiJk","contentDetails":{"duration":"PT3M"}}]}')
    $page = $service.GetChannelVideosPageAsync('UCexample', $null, $token).GetAwaiter().GetResult()
    Assert ($page.Videos.Count -eq 1 -and $page.NextPageToken -eq 'UPLOADS-2') 'Channel uploads return a continuation token'
    Assert ($handler.Requests[$handler.Requests.Count - 2].Contains('playlistId=UUexample')) 'Channel videos come from the uploads playlist'
    $handler.Responses.Enqueue('{"items":[]}')
    $page = $service.GetChannelVideosPageAsync('UCexample', 'UPLOADS-2', $token).GetAwaiter().GetResult()
    Assert ($page.Videos.Count -eq 0 -and !$page.NextPageToken) 'Channel upload pagination handles an empty final page'
    Assert ($handler.Requests[$handler.Requests.Count - 1].Contains('pageToken=UPLOADS-2')) 'Channel continuation token is forwarded'

    $playlistStart = $handler.Requests.Count
    $handler.Responses.Enqueue('{"nextPageToken":"PLAYLISTS /?=+","items":[{"id":"PLone","snippet":{"title":"Creator mix","description":"Public list","channelId":"UCowner","channelTitle":"Owner channel","thumbnails":{"medium":{"url":"https://img/playlist.jpg"}}},"contentDetails":{"itemCount":"0"}},{"id":"PLtwo","snippet":{"title":"Unknown count"},"contentDetails":{}},{"id":"PLthree","snippet":{"title":"Invalid count"},"contentDetails":{"itemCount":"-2"}}]}')
    $playlistPage = $service.GetChannelPlaylistsPageAsync('UC owner/1', $null, $token).GetAwaiter().GetResult()
    $playlistRequest = $handler.Requests[$playlistStart]
    Assert ($playlistRequest.Contains('/playlists?') -and $playlistRequest.Contains('channelId=' + [Uri]::EscapeDataString('UC owner/1')) -and $playlistRequest.Contains('maxResults=25')) 'Creator catalog uses playlists.list with an escaped channel ID and page size 25'
    Assert ($playlistRequest.Contains('part=snippet,contentDetails') -and !$playlistRequest.Contains('q=')) 'Creator catalog requests playlist metadata directly instead of searching'
    Assert ($playlistPage.Playlists.Count -eq 3 -and $playlistPage.NextPageToken -eq 'PLAYLISTS /?=+') 'Creator catalog returns one page and its opaque continuation token'
    Assert ($playlistPage.Playlists[0].ChannelId -eq 'UCowner' -and $playlistPage.Playlists[0].ChannelTitle -eq 'Owner channel' -and $playlistPage.Playlists[0].ThumbnailUrl -eq 'https://img/playlist.jpg') 'Creator playlist metadata retains owner and thumbnail details'
    Assert ($playlistPage.Playlists[0].ItemCount -eq 0 -and $null -eq $playlistPage.Playlists[1].ItemCount -and $null -eq $playlistPage.Playlists[2].ItemCount) 'Playlist catalog distinguishes zero, missing and invalid item counts'
    $handler.Responses.Enqueue('{"items":[]}')
    $emptyPlaylistPage = $service.GetChannelPlaylistsPageAsync('UCowner', 'PLAYLISTS /?=+', $token).GetAwaiter().GetResult()
    Assert ($handler.Requests[$handler.Requests.Count - 1].Contains('pageToken=' + [Uri]::EscapeDataString('PLAYLISTS /?=+')) -and $emptyPlaylistPage.Playlists.Count -eq 0 -and !$emptyPlaylistPage.NextPageToken) 'Creator catalog escapes continuation tokens and handles an empty final page'

    $playlistVideosStart = $handler.Requests.Count
    $handler.Responses.Enqueue('{"nextPageToken":"VIDEOS-2","items":[{"snippet":{"title":"First occurrence","description":"first","resourceId":{"videoId":"duplicate001"},"videoOwnerChannelId":"UCactual","videoOwnerChannelTitle":"Actual owner","thumbnails":{"medium":{"url":"https://img/first.jpg"}}}},{"snippet":{"title":"Second occurrence","resourceId":{"videoId":"duplicate001"},"videoOwnerChannelId":"UCactual","videoOwnerChannelTitle":"Actual owner"}},{"snippet":{"title":"Unavailable","resourceId":{"videoId":"missing00001"}}}]}')
    $handler.Responses.Enqueue('{"items":[{"id":"duplicate001","contentDetails":{"duration":"PT2M"},"statistics":{"viewCount":"5"}}]}')
    $playlistVideoPage = $service.GetPlaylistVideosPageAsync('PL id/1', $null, $token).GetAwaiter().GetResult()
    $playlistItemsRequest = $handler.Requests[$playlistVideosStart]
    $playlistDetailsRequest = $handler.Requests[$playlistVideosStart + 1]
    Assert ($playlistItemsRequest.Contains('/playlistItems?') -and $playlistItemsRequest.Contains('playlistId=' + [Uri]::EscapeDataString('PL id/1')) -and $playlistItemsRequest.Contains('maxResults=25')) 'Remote playlist viewer requests one escaped 25-item page'
    Assert ($playlistVideoPage.NextPageToken -eq 'VIDEOS-2' -and $playlistVideoPage.Videos.Count -eq 2 -and $playlistVideoPage.Videos[0].Id -eq $playlistVideoPage.Videos[1].Id) 'Playlist page retains order and repeated video IDs while omitting unavailable videos'
    Assert ($playlistVideoPage.Videos[0].Title -eq 'First occurrence' -and $playlistVideoPage.Videos[0].ChannelId -eq 'UCactual' -and $playlistVideoPage.Videos[0].ChannelTitle -eq 'Actual owner') 'Playlist videos preserve playlist snippet and actual video-owner metadata'
    Assert ($playlistDetailsRequest.Contains('/videos?') -and $playlistDetailsRequest.Contains('id=') -and
            $playlistDetailsRequest.Contains('duplicate001') -and $playlistDetailsRequest.Contains('missing00001') -and
            ([regex]::Matches($playlistDetailsRequest, 'duplicate001')).Count -eq 1 -and
            $handler.Requests.Count -eq $playlistVideosStart + 2) 'Playlist enrichment batches distinct page IDs in one additional request'
    $handler.Responses.Enqueue('{"items":[]}')
    $finalPlaylistVideos = $service.GetPlaylistVideosPageAsync('PLone', 'VIDEOS-2', $token).GetAwaiter().GetResult()
    Assert ($handler.Requests[$handler.Requests.Count - 1].Contains('pageToken=VIDEOS-2') -and $finalPlaylistVideos.Videos.Count -eq 0 -and !$finalPlaylistVideos.NextPageToken) 'Playlist video continuation is forwarded and empty pages terminate'
    Assert ($handler.Responses.Count -eq 0) 'All expected mock responses were consumed'

    $handler.Responses.Enqueue('{"nextPageToken":"MUSIC-2","items":[{"id":"music000001","snippet":{"title":"Music one"},"contentDetails":{"duration":"PT2M"},"statistics":{"viewCount":"0","likeCount":"12","commentCount":"3"}}]}')
    $handler.Responses.Enqueue('{"items":[{"id":"music000002","snippet":{"title":"Music two"},"contentDetails":{"duration":"PT4M"},"statistics":{"viewCount":"42"}}]}')
    $categoryPage = $service.GetPopularVideosPageAsync('CA', '10', $null, $token).GetAwaiter().GetResult()
    Assert ($categoryPage.Videos.Count -eq 1 -and $categoryPage.Videos[0].ViewCount -eq 0 -and $categoryPage.Videos[0].LikeCount -eq 12 -and $categoryPage.Videos[0].CommentCount -eq 3) 'Category page preserves a reported zero and parses available statistics'
    Assert ($handler.Requests[$handler.Requests.Count - 1].Contains('regionCode=CA') -and $handler.Requests[$handler.Requests.Count - 1].Contains('videoCategoryId=10')) 'Category request includes region and category'
    $categoryPage2 = $service.GetPopularVideosPageAsync('CA', '10', 'MUSIC-2', $token).GetAwaiter().GetResult()
    Assert ($categoryPage2.Videos[0].ViewCount -eq 42 -and $null -eq $categoryPage2.Videos[0].LikeCount -and $null -eq $categoryPage2.Videos[0].CommentCount) 'Missing statistics remain null while supplied values parse'
    Assert ($handler.Requests[$handler.Requests.Count - 1].Contains('regionCode=CA') -and $handler.Requests[$handler.Requests.Count - 1].Contains('videoCategoryId=10') -and $handler.Requests[$handler.Requests.Count - 1].Contains('pageToken=MUSIC-2')) 'Category continuation retains region, category, and page token'

    $handler.Responses.Enqueue('{"nextPageToken":"SAME","items":[]}')
    $sameTokenPage = $service.GetPopularVideosPageAsync('CA', '10', 'SAME', $token).GetAwaiter().GetResult()
    Assert ($sameTokenPage.NextPageToken -eq 'SAME') 'API response retains a repeated token for view-model termination handling'

    $handler.Responses.Enqueue('{"items":[{"id":"video000001","snippet":{"title":"Detail"},"contentDetails":{"duration":"PT9M"},"statistics":{"viewCount":"100","likeCount":"0","commentCount":"8"}}]}')
    $detail = $service.GetVideoAsync('video000001', $token).GetAwaiter().GetResult()
    Assert ($detail.ViewCount -eq 100 -and $detail.LikeCount -eq 0 -and $detail.CommentCount -eq 8 -and $detail.Duration -eq 540) 'Video details parse duration and statistics including zero'
    $handler.Responses.Enqueue('{"items":[{"snippet":{"title":"Avatar channel","description":"About","customUrl":"@avatar","publishedAt":"2020-01-02T00:00:00Z","thumbnails":{"high":{"url":"https://img/avatar.jpg"}}},"brandingSettings":{"image":{"bannerExternalUrl":"https://img/banner.jpg"}},"statistics":{"subscriberCount":"0"},"contentDetails":{"relatedPlaylists":{"uploads":"UUavatar"}}}]}')
    $avatarChannel = $service.GetChannelAsync('UCAvatar', $token).GetAwaiter().GetResult()
    Assert ($avatarChannel.ThumbnailUrl -eq 'https://img/avatar.jpg' -and $avatarChannel.BannerUrl -eq 'https://img/banner.jpg') 'Channel avatar and banner URLs parse from API metadata'
    Assert ($avatarChannel.SubscriberCount -eq 0 -and $null -eq $avatarChannel.ViewCount) 'Channel statistics preserve zero and leave missing counts null'
    $handler.Responses.Enqueue('{"items":[{"snippet":{"topLevelComment":{"snippet":{"authorDisplayName":"Commenter","textDisplay":"Hello","authorProfileImageUrl":"https://img/commenter.jpg","publishedAt":"2024-01-02T00:00:00Z"}}}}]}')
    $comments = $service.GetCommentsAsync('video000001', $token).GetAwaiter().GetResult()
    Assert ($comments.Count -eq 1 -and $comments[0].ThumbnailUrl -eq 'https://img/commenter.jpg') 'Comment author avatar URL is retained'
    Assert ($handler.Requests[$handler.Requests.Count - 1].Contains('maxResults=20')) 'Legacy comments request retains its twenty-item first page'

    $commentItems = @()
    for ($index = 0; $index -lt 10; $index++) {
        $commentItems += @{
            id = ('thread-' + $index)
            snippet = @{ topLevelComment = @{
                id = ('comment-' + $index)
                snippet = @{ authorDisplayName = ('Author ' + $index); textDisplay = ('Comment ' + $index); authorProfileImageUrl = ('https://img/comment-' + $index + '.jpg'); publishedAt = '2024-01-02T03:04:05Z' }
            } }
        }
    }
    $handler.Responses.Enqueue((@{ nextPageToken = 'NEXT /?=+'; items = $commentItems } | ConvertTo-Json -Depth 10 -Compress))
    $commentRequestIndex = $handler.Requests.Count
    $commentPage = $service.GetCommentsPageAsync('video id/1', $null, $token).GetAwaiter().GetResult()
    $commentRequest = $handler.Requests[$commentRequestIndex]
    Assert ($commentPage.Comments.Count -eq 10 -and $commentRequest.Contains('maxResults=10')) 'Comment paging requests ten top-level comments'
    Assert ($commentRequest.Contains('videoId=' + [Uri]::EscapeDataString('video id/1')) -and $commentRequest.Contains('textFormat=plainText')) 'Comment paging escapes the video ID and keeps plain text'
    Assert ($commentPage.NextPageToken -eq 'NEXT /?=+' -and $commentPage.Comments[0].Id -eq 'comment-0') 'Comment paging returns continuation token and stable top-level comment IDs'
    Assert ($commentPage.Comments[0].Author -eq 'Author 0' -and $commentPage.Comments[0].Text -eq 'Comment 0' -and $commentPage.Comments[0].ThumbnailUrl -eq 'https://img/comment-0.jpg' -and ![string]::IsNullOrEmpty($commentPage.Comments[0].PublishedText)) 'Comment paging preserves author, text, avatar and publication date'

    $handler.Responses.Enqueue('{"items":[{"id":"thread-fallback","snippet":{"topLevelComment":{"snippet":{"authorDisplayName":"Fallback","textDisplay":"No comment ID","publishedAt":"2024-02-03T00:00:00Z"}}}}]}')
    $nextToken = 'NEXT /?=+'
    $commentPage2 = $service.GetCommentsPageAsync('video id/1', $nextToken, $token).GetAwaiter().GetResult()
    $commentRequest = $handler.Requests[$handler.Requests.Count - 1]
    Assert ($commentRequest.Contains('pageToken=' + [Uri]::EscapeDataString($nextToken)) -and $commentPage2.Comments[0].Id -eq 'thread-fallback') 'Comment continuation escapes its token and falls back to thread ID'
    Assert ($commentPage2.Comments.Count -eq 1 -and !$commentPage2.NextPageToken) 'Short final comment page reports exhaustion'
    $handler.Responses.Enqueue('{"items":[]}')
    $emptyCommentPage = $service.GetCommentsPageAsync('video000001', 'empty-final', $token).GetAwaiter().GetResult()
    Assert ($emptyCommentPage.Comments.Count -eq 0 -and !$emptyCommentPage.NextPageToken) 'Empty final comment result returns an empty page without a continuation token'

    $twentyItems = @()
    for ($index = 0; $index -lt 20; $index++) {
        $twentyItems += @{ id = ('legacy-thread-' + $index); snippet = @{ topLevelComment = @{ id = ('legacy-comment-' + $index); snippet = @{ textDisplay = ('Legacy ' + $index) } } } }
    }
    $handler.Responses.Enqueue((@{ items = $twentyItems } | ConvertTo-Json -Depth 10 -Compress))
    $legacyComments = $service.GetCommentsAsync('video000002', $token).GetAwaiter().GetResult()
    Assert ($legacyComments.Count -eq 20 -and $handler.Requests[$handler.Requests.Count - 1].Contains('maxResults=20')) 'Legacy comment API still returns twenty comments'

    function GetVideoWithPlayer([string]$id, [string]$duration, $player) {
        $payload = @{ items = @(@{ id = $id; snippet = @{ title = $id }; contentDetails = @{ duration = $duration }; player = $player }) } | ConvertTo-Json -Depth 10 -Compress
        $handler.Responses.Enqueue($payload)
        $before = $handler.Requests.Count
        $result = $service.GetVideoAsync($id, $token).GetAwaiter().GetResult()
        $request = $handler.Requests[$before]
        [void](Assert ($handler.Requests.Count -eq $before + 1 -and $request.Contains('player') -and $request.Contains('maxWidth=480')) 'Video details request embed dimensions in one bounded API call')
        return $result
    }
    $shortZeroDuration = GetVideoWithPlayer 'embed-zero' 'PT0S' @{ embedWidth = 240; embedHeight = 400 }
    $short299 = GetVideoWithPlayer 'embed-299' 'PT4M59S' @{ embedWidth = 240; embedHeight = 400 }
    $short300 = GetVideoWithPlayer 'embed-300' 'PT5M' @{ embedWidth = 240; embedHeight = 400 }
    $long301 = GetVideoWithPlayer 'embed-301' 'PT5M1S' @{ embedWidth = 240; embedHeight = 400 }
    $landscapeShort = GetVideoWithPlayer 'embed-landscape-short' 'PT2M' @{ embedWidth = 400; embedHeight = 240 }
    $landscapeLong = GetVideoWithPlayer 'embed-landscape-long' 'PT6M' @{ embedWidth = 400; embedHeight = 240 }
    $squareVideo = GetVideoWithPlayer 'embed-square' 'PT2M' @{ embedWidth = 300; embedHeight = 300 }
    $missingDimensions = GetVideoWithPlayer 'embed-missing' 'PT2M' @{}
    $zeroDimension = GetVideoWithPlayer 'embed-zero-dimension' 'PT2M' @{ embedWidth = 240; embedHeight = 0 }
    $invalidDimensions = GetVideoWithPlayer 'embed-invalid' 'PT2M' @{ embedWidth = 'oops'; embedHeight = '0' }
    $overflowDimensions = GetVideoWithPlayer 'embed-overflow' 'PT2M' @{ embedWidth = '2147483648'; embedHeight = 400 }
    Assert ($null -eq $shortZeroDuration.IsShort -and $short299.IsShort -eq $true -and $short300.IsShort -eq $true -and $long301.IsShort -eq $false) 'Portrait duration boundary classifies 0 as unknown, 299/300 as Short, and 301 as Video'
    Assert ($short299.EmbedWidth -eq 240 -and $short299.EmbedHeight -eq 400 -and $landscapeShort.IsShort -eq $false -and $landscapeLong.IsShort -eq $false -and $squareVideo.IsShort -eq $false) 'Embed dimensions parse and landscape or square videos remain Videos at either duration'
    Assert ($null -eq $missingDimensions.IsShort -and $null -eq $zeroDimension.IsShort -and $null -eq $zeroDimension.EmbedHeight -and
            $null -eq $invalidDimensions.IsShort -and $null -eq $invalidDimensions.EmbedWidth -and $null -eq $invalidDimensions.EmbedHeight -and
            $null -eq $overflowDimensions.IsShort -and $null -eq $overflowDimensions.EmbedWidth) 'Missing, zero, invalid and overflowing embed dimensions remain unknown'
    $nonFiniteVideo = New-Instance 'uYouWin.Models.Video'
    $nonFiniteVideo.EmbedWidth = 240
    $nonFiniteVideo.EmbedHeight = 400
    $nonFiniteVideo.Duration = [double]::PositiveInfinity
    Assert ($null -eq $nonFiniteVideo.IsShort) 'Infinite duration does not guess a Shorts classification'
    $nonFiniteVideo.Duration = [double]::NaN
    Assert ($null -eq $nonFiniteVideo.IsShort) 'NaN duration does not guess a Shorts classification'

    $handler.Responses.Enqueue('{"items":[{"id":"popular00001","snippet":{"title":"Popular"},"contentDetails":{"duration":"PT1M"},"statistics":{"viewCount":"7","likeCount":"2","commentCount":"1"}}]}')
    $popular = $service.GetPopularVideosPageAsync('CA', $null, $token).GetAwaiter().GetResult()
    Assert ($popular.Videos[0].ViewCount -eq 7 -and $popular.Videos[0].LikeCount -eq 2 -and $popular.Videos[0].CommentCount -eq 1) 'Popular video results include statistics'

    $handler.Responses.Enqueue('{"items":[{"id":{"videoId":"enriched0001"},"snippet":{"title":"Enriched"}}]}')
    $handler.Responses.Enqueue('{"items":[{"id":"enriched0001","contentDetails":{"duration":"PT3M"},"statistics":{"viewCount":"9","likeCount":"4"},"player":{"embedWidth":240,"embedHeight":400}}]}')
    $enrichmentStart = $handler.Requests.Count
    $searchPage = $service.SearchPageAsync('enriched', $null, $token).GetAwaiter().GetResult()
    Assert ($searchPage.Videos[0].ViewCount -eq 9 -and $searchPage.Videos[0].LikeCount -eq 4 -and $null -eq $searchPage.Videos[0].CommentCount) 'Search enrichment parses statistics and leaves missing values null'
    Assert ($handler.Requests.Count -eq $enrichmentStart + 2 -and $handler.Requests[$enrichmentStart + 1].Contains('player') -and $handler.Requests[$enrichmentStart + 1].Contains('maxWidth=480')) 'Search enrichment batches embed dimensions without extra per-video requests'
    Assert ($searchPage.Videos[0].EmbedWidth -eq 240 -and $searchPage.Videos[0].EmbedHeight -eq 400 -and $searchPage.Videos[0].IsShort -eq $true) 'Batched search enrichment classifies portrait Short metadata'

    $handler.Responses.Enqueue('{"items":[{"id":"active000001","snippet":{"title":"Active request"}}]}')
    $lateSuccessTask = $homeViewModel.LoadCategoryAsync('late-success', 'Late success')
    WaitForRequest 'videoCategoryId=late-success'
    $homeViewModel.LoadCategoryAsync('active', 'Active').GetAwaiter().GetResult()
    $lateResponse = [Net.Http.HttpResponseMessage]::new([Net.HttpStatusCode]::OK)
    $lateResponse.Content = [Net.Http.StringContent]::new('{"items":[{"id":"late0000001","snippet":{"title":"Stale"}}]}')
    $handler.LateSuccess.SetResult($lateResponse)
    $lateSuccessTask.GetAwaiter().GetResult()
    Assert ($homeViewModel.HeaderText -eq 'Active' -and $homeViewModel.Videos.Count -eq 1 -and $homeViewModel.Videos[0].Id -eq 'active000001') 'Late success from a superseded category cannot replace active results'

    $lateFailureTask = $homeViewModel.LoadCategoryAsync('late-failure', 'Late failure')
    WaitForRequest 'videoCategoryId=late-failure'
    $homeViewModel.LoadCategoryAsync('active', 'Active after failure').GetAwaiter().GetResult()
    $handler.LateFailure.SetException((New-Object InvalidOperationException('Late failure')))
    $lateFailureTask.GetAwaiter().GetResult()
    Assert ($homeViewModel.HeaderText -eq 'Active after failure' -and $homeViewModel.Videos[0].Id -eq 'active000001') 'Late failure from a superseded category cannot replace active status'

    $cancelTask = $homeViewModel.LoadCategoryAsync('late-canceled', 'Canceled')
    WaitForRequest 'videoCategoryId=late-canceled'
    $homeViewModel.CancelPendingLoad()
    $canceledResponse = [Net.Http.HttpResponseMessage]::new([Net.HttpStatusCode]::OK)
    $canceledResponse.Content = [Net.Http.StringContent]::new('{"items":[{"id":"late0000002","snippet":{"title":"Canceled stale"}}]}')
    $handler.LateCanceled.SetResult($canceledResponse)
    $cancelTask.GetAwaiter().GetResult()
    Assert (!$homeViewModel.IsBusy -and $homeViewModel.Videos[0].Id -eq 'active000001') 'CancelPendingLoad keeps the current results after an API handler ignores cancellation'

    Write-Output 'All API pagination checks passed.'
} finally {
    $http.Dispose()
    $dataField.SetValue($null, $null)
    [IO.Directory]::Delete($temp, $true)
}
