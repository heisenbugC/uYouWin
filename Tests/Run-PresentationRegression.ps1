param([string]$AssemblyPath = (Join-Path $PSScriptRoot '..\bin\Release\uYouWin.exe'))
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$AssemblyPath = (Resolve-Path $AssemblyPath).Path
$bin = Split-Path $AssemblyPath
foreach ($dependency in Get-ChildItem $bin -Filter '*.dll') {
    try { [void][Reflection.Assembly]::LoadFrom($dependency.FullName) } catch [BadImageFormatException] { }
}
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName WindowsBase
function Assert($condition, [string]$message) {
    if (!$condition) { throw ('FAIL: ' + $message) }
    Write-Output ('PASS: ' + $message)
}
function Get-LocSource([string]$value) {
    if ($value -match "^\{loc:Loc Source='(.*)'\}$") { return $matches[1] }
    return $value
}
function Find-Image([Windows.DependencyObject]$node) {
    if ($node -is [Windows.Controls.Image]) { return $node }
    for ($child = 0; $child -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($node); $child++) {
        $match = Find-Image ([Windows.Media.VisualTreeHelper]::GetChild($node, $child))
        if ($null -ne $match) { return $match }
    }
    return $null
}
function Find-VisualType([Windows.DependencyObject]$node, [Type]$type) {
    if ($type.IsInstanceOfType($node)) { return $node }
    for ($child = 0; $child -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($node); $child++) {
        $match = Find-VisualType ([Windows.Media.VisualTreeHelper]::GetChild($node, $child)) $type
        if ($null -ne $match) { return $match }
    }
    return $null
}
function Set-SortMode([Windows.Controls.ComboBox]$control, [string]$mode) {
    for ($itemIndex = 0; $itemIndex -lt $control.Items.Count; $itemIndex++) {
        if ($control.Items[$itemIndex].Tag -eq $mode) {
            $control.SelectedIndex = $itemIndex
            return
        }
    }
    throw ('Sort mode not found: ' + $mode)
}
[xml]$video = [IO.File]::ReadAllText((Join-Path $root 'Views\VideoPage.xaml'))
[xml]$overlay = [IO.File]::ReadAllText((Join-Path $root 'Views\FullScreenOverlayWindow.xaml'))
[xml]$subscriptions = [IO.File]::ReadAllText((Join-Path $root 'Views\SubsPage.xaml'))
$xamlNs = 'http://schemas.microsoft.com/winfx/2006/xaml'
$placeholder = $video.SelectSingleNode('//*[local-name()="VideoViewport" and @*[local-name()="Name"]="VideoViewportPlaceholder"]')
Assert ($null -ne $placeholder -and $null -eq $video.SelectSingleNode('//*[local-name()="MediaPlayerElement" or local-name()="PlaybackSurfaceHost"]')) 'Video page contains only a passive viewport'
$code = [IO.File]::ReadAllText((Join-Path $root 'Views\VideoPage.xaml.cs'))
Assert ($code.Contains('ShowVideoSurface(RootGrid)') -and $code.Contains('HideVideoSurface(RootGrid)') -and !$code.Contains('SetMediaPlayer(')) 'Video page delegates surface visibility without detaching the shared player'
Assert ($code.Contains('if (isReturn && _playbackViewModel.CurrentVideo != null)') -and
        $code.Contains('bool sameVideo = _playbackViewModel.CurrentVideo?.Id == _video.Id') -and
        $code.Contains('_playbackViewModel.TryAdoptPlaylistContext(_video, _playlist)') -and
        $code.Contains('await _playbackViewModel.PlayAsync(_video, _playlist)')) 'Same-video playlist navigation adopts queue context while Back retains active playback'
[xml]$main = [IO.File]::ReadAllText((Join-Path $root 'MainWindow.xaml'))
$surfaceHostNode = $main.SelectSingleNode('//*[local-name()="PlaybackSurfaceHost"]')
Assert ($null -ne $surfaceHostNode -and $surfaceHostNode.ParentNode.LocalName -eq 'VideoViewport') 'MainWindow owns one persistent surface in a finite viewport'
$mainCode = [IO.File]::ReadAllText((Join-Path $root 'MainWindow.xaml.cs'))
Assert ($mainCode.Contains('PlaybackSurface.BindPlayer(') -and $mainCode.Contains('PlaybackSurface.Shutdown()') -and
        $mainCode.Contains('ReferenceEquals(_surfaceTarget, viewport)')) 'Surface is bound once and owner-scoped visibility ends at shutdown'
$viewportCode = [IO.File]::ReadAllText((Join-Path $root 'Views\VideoViewport.cs'))
Assert ($viewportCode.Contains('SetNativeBounds(native, size)') -and $viewportCode.Contains('SetNativeBounds(presenter, size)') -and
        $viewportCode.Contains('presenter.Stretch = Windows.UI.Xaml.Media.Stretch.Uniform')) 'Both native element and presenter are bounded with uniform scaling'
foreach ($icon in $overlay.SelectNodes('//*[local-name()="FontIcon"]')) {
    Assert ($icon.GetAttribute('FontSize') -eq '16') 'Player Segoe glyph size is 16 pixels'
}

$controlsBar = $overlay.SelectSingleNode('//*[@*[local-name()="Name"]="ControlsBar"]')
$qualityPopup = $overlay.SelectSingleNode('//*[local-name()="Popup" and @*[local-name()="Name"]="QualityPopup"]')
$buttons = @($controlsBar.SelectNodes('.//*[local-name()="Button" and not(ancestor::*[local-name()="Popup"])]'))
$allButtons = @($overlay.SelectNodes('//*[local-name()="Button"]'))
Assert ($buttons.Count -eq 11 -and $allButtons.Count -eq 12 -and
        $allButtons.Count - $buttons.Count -eq 1 -and
        $null -ne $qualityPopup -and $null -ne $qualityPopup.SelectSingleNode('.//*[local-name()="Button" and @*[local-name()="Name"]="ApplyQualityButton"]')) 'ControlsBar has eleven icon buttons, with popup Apply excluded from the icon count'
$applyQuality = $overlay.SelectSingleNode('//*[local-name()="Button" and @*[local-name()="Name"]="ApplyQualityButton"]')
Assert ($null -ne $applyQuality -and $applyQuality.GetAttribute('Click') -eq 'ApplyQuality_Click') 'Quality Apply button is inside the quality popup and has an async handler'
foreach ($button in $buttons) {
    if ($null -ne $button.SelectSingleNode('./*[local-name()="Image"]')) {
        Assert ($button.GetAttribute('Style') -eq '{StaticResource VideoIconButtonStyle}') ($button.GetAttribute('Click') + ' uses borderless custom-icon styling')
    }
    $expected = if ($button.GetAttribute('Click') -eq 'PlayPause_Click') { '45' } else { '41' }
    Assert ($button.GetAttribute('Width') -eq $expected -and $button.GetAttribute('Height') -eq $expected) ($button.GetAttribute('Click') + ' has size increased by five')
}
$expectedMargins = @{
    PlayPause_Click = '9,0,0,0'; SeekForward_Click = '9,0,0,0'; Next_Click = '13,0,0,0';
    Subtitle_Click = '5,0,0,0'; Volume_Click = '5,0,0,0'; Info_Click = '5,0,0,0';
    Playlist_Click = '13,0,0,0'; FullScreen_Click = '9,0,0,0'
}
foreach ($button in $buttons) {
    $click = $button.GetAttribute('Click')
    if ($expectedMargins.ContainsKey($click)) {
        Assert ($button.GetAttribute('Margin') -eq $expectedMargins[$click]) ($click + ' has gap increased by five')
    }
}
$seekBack = $overlay.SelectSingleNode('//*[@Click="SeekBack_Click"]')
Assert ($seekBack.ParentNode.GetAttribute('Margin') -eq '9,0,0,0') 'Previous/seek button group gap increased by five'
$ring = $overlay.SelectSingleNode('//*[local-name()="ProgressRing"]')
Assert ($null -ne $ring -and $ring.GetAttribute('IsActive') -eq 'False') 'ModernWpf loading ring exists and starts inactive'
$videoQuality = $overlay.SelectSingleNode('//*[local-name()="ComboBox" and @*[local-name()="Name"]="VideoQualityComboBox"]')
$audioQuality = $overlay.SelectSingleNode('//*[local-name()="ComboBox" and @*[local-name()="Name"]="AudioQualityComboBox"]')
$videoOptions = @($videoQuality.SelectNodes('./*[local-name()="ComboBoxItem"]') | ForEach-Object { $_.GetAttribute('Tag') })
$audioOptions = @($audioQuality.SelectNodes('./*[local-name()="ComboBoxItem"]') | ForEach-Object { $_.GetAttribute('Tag') })
Assert ($null -ne $qualityPopup -and $videoOptions -join ',' -eq '480,720,1080,1440,2160,0' -and
        $audioOptions -join ',' -eq '128,256') 'Current-video popup exposes the global video and AAC target options'
$overlayQualityButton = $controlsBar.SelectSingleNode('.//*[local-name()="Button" and @*[local-name()="Name"]="QualityButton"]')
Assert ($null -ne $overlayQualityButton -and $overlayQualityButton.GetAttribute('Click') -eq 'Quality_Click' -and
        $overlayQualityButton.SelectSingleNode('.//*[local-name()="FontIcon"]').GetAttribute('Glyph') -eq [string][char]0xE713 -and
        @($qualityPopup.SelectNodes('.//*[local-name()="TextBlock"]') | Where-Object { (Get-LocSource $_.GetAttribute('Text')).Contains('Applies to this video') -and (Get-LocSource $_.GetAttribute('Text')).Contains('nearest compatible') }).Count -gt 0) 'Quality popup explains per-video scope and nearest compatible selection'
$overlayCode = [IO.File]::ReadAllText((Join-Path $root 'Views\FullscreenOverlayWindow.xaml.cs'))
Assert ($overlayCode.Contains('playback.IsOpening') -and $overlayCode.Contains('MediaPlaybackState.Opening') -and
        $overlayCode.Contains('playback.IsChangingQuality') -and $overlayCode.Contains('Changing quality') -and
        $overlayCode.Contains('Seeking') -and $overlayCode.Contains('Buffering') -and
        $overlayCode.Contains('LoadingRing.IsActive = loading && IsVisible') -and
        $overlayCode.Contains('QualityPopup.IsOpen') -and $overlayCode.Contains('LoadingIndicator.Visibility = Visibility.Collapsed') -and
        $overlayCode.Contains('LoadingRing.IsActive = false') -and $overlayCode.Contains('ClosePopups();')) 'Loading animation follows quality/open/seek/buffer state and detach/hide cleanup'
$qualityApplyStart = $overlayCode.IndexOf('private async void ApplyQuality_Click')
$qualityApplyEnd = $overlayCode.IndexOf('private void Playlist_Click', $qualityApplyStart)
$qualityApplyCode = $overlayCode.Substring($qualityApplyStart, $qualityApplyEnd - $qualityApplyStart)
Assert ($qualityApplyStart -ge 0 -and $qualityApplyCode.Contains('await RunPlaybackAsync(() => playback.SetPlaybackQualityAsync(videoQuality, audioQuality))') -and
        $qualityApplyCode.Contains('QualityPopup.IsOpen = false') -and $qualityApplyCode.Contains('_applyingQuality = true')) 'Apply awaits the VM quality operation through playback error handling'
$qualityClickStart = $overlayCode.IndexOf('private void Quality_Click')
$qualityClickEnd = $overlayCode.IndexOf('private static void SelectQuality', $qualityClickStart)
$qualityClickCode = $overlayCode.Substring($qualityClickStart, $qualityClickEnd - $qualityClickStart)
Assert ($qualityClickCode.Contains('playback.IsOpening') -and $qualityClickCode.Contains('playback.CurrentVideoQuality') -and
        $qualityClickCode.Contains('playback.CurrentAudioQuality') -and $qualityClickCode.Contains('SelectQuality') -and
        $qualityClickCode.Contains('ControlsBar.Visibility = Visibility.Visible')) 'Opening initializes both selectors from committed VM values and keeps controls visible'
$style = $video.SelectSingleNode('//*[local-name()="Style" and @TargetType="TextBlock"]/*[local-name()="Setter" and @Property="Foreground"]')
Assert ($style.GetAttribute('Value') -eq '{DynamicResource SystemControlForegroundBaseHighBrush}') 'Video text responds to runtime theme changes'
$title = @($subscriptions.SelectNodes('//*[local-name()="TextBlock"]') | Where-Object { (Get-LocSource $_.GetAttribute('Text')) -eq 'Subscriptions' } | Select-Object -First 1)
Assert ($title.GetAttribute('Foreground') -eq '{DynamicResource SystemControlForegroundBaseHighBrush}') 'Subscriptions heading has theme contrast'
$channel = $subscriptions.SelectSingleNode('//*[local-name()="TextBlock" and @Text="{Binding ChannelName}"]')
Assert ($null -ne $channel -and $channel.GetAttribute('Foreground') -eq '{DynamicResource SystemControlForegroundBaseHighBrush}') 'Subscriptions explicitly display channel names with theme contrast'

[xml]$homeXaml = [IO.File]::ReadAllText((Join-Path $root 'Views\HomePage.xaml'))
$tabs = $homeXaml.SelectSingleNode('//*[local-name()="TabControl" and @*[local-name()="Name"]="CategoryTabs"]')
$categoryHeaders = @($tabs.SelectNodes('./*[local-name()="TabItem"]') | ForEach-Object { Get-LocSource $_.GetAttribute('Header') })
Assert ($categoryHeaders -join ',' -eq 'My Subscriptions,Trending,Music,Gaming,News,Sports') 'Home opens with My Subscriptions before the available categories'
$categoryTags = @($tabs.SelectNodes('./*[local-name()="TabItem"]') | ForEach-Object { $_.GetAttribute('Tag') })
Assert ($categoryTags -join ',' -eq 'subscriptions,,10,20,25,17' -and $tabs.GetAttribute('SelectedIndex') -eq '0') 'Home selects subscriptions first and preserves category IDs'
$homeCode = [IO.File]::ReadAllText((Join-Path $root 'Views\HomePage.xaml.cs'))
Assert ($homeCode.Contains('LoadSubscriptionsAsync()') -and $homeCode.Contains('StringComparison.Ordinal') -and $homeCode.Contains('_suppressTabSelection')) 'Home routes the private subscriptions tab and avoids a duplicate blank-search load'
$results = $homeXaml.SelectSingleNode('//*[local-name()="ListBox" and @*[local-name()="Name"]="ResultsListBox"]')
Assert ($results.GetAttribute('VirtualizingPanel.IsVirtualizing') -eq 'True' -and
        $results.GetAttribute('VirtualizingPanel.VirtualizationMode') -eq 'Recycling' -and
        $results.GetAttribute('ScrollViewer.CanContentScroll') -eq 'True') 'Home results use recycling virtualization with logical scrolling'
$thumbnail = $results.SelectSingleNode('.//*[local-name()="Image" and contains(@Source,"ThumbnailUrl")]')
Assert ($null -ne $thumbnail -and $thumbnail.GetAttribute('Source').Contains('BoundedImageConverter') -and
        $thumbnail.GetAttribute('Source').Contains('ConverterParameter=440')) 'Home thumbnails use bounded URI decoding'

[xml]$video = [IO.File]::ReadAllText((Join-Path $root 'Views\VideoPage.xaml'))
foreach ($name in @('VideoStatisticsText','VideoPublishedText','VideoDurationText','DetailChannelAvatar','DetailsStatus')) {
    Assert ($null -ne $video.SelectSingleNode('//*[@*[local-name()="Name"]="' + $name + '"]')) ('Video detail view exposes ' + $name)
}
$description = @($video.SelectNodes('//*[local-name()="Expander"]') | Where-Object { (Get-LocSource $_.GetAttribute('Header')) -eq 'Description' } | Select-Object -First 1)
Assert ($null -ne $description) 'Video description is expandable'
$commentAvatar = $video.SelectSingleNode('//*[local-name()="ItemsControl" and @*[local-name()="Name"]="CommentsList"]//*[local-name()="Image" and contains(@Source,"ThumbnailUrl")]')
Assert ($null -ne $commentAvatar -and $commentAvatar.GetAttribute('Source').Contains('BoundedImageConverter') -and
        $commentAvatar.GetAttribute('Source').Contains('ConverterParameter=72')) 'Comment avatars use bounded URI decoding'
$comments = $video.SelectSingleNode('//*[local-name()="ItemsControl" and @*[local-name()="Name"]="CommentsList"]')
$loadComments = $comments.SelectSingleNode('./following-sibling::*[1]')
Assert ($null -ne $loadComments -and $loadComments.LocalName -eq 'Button' -and
        $loadComments.GetAttribute('x:Name') -eq 'LoadMoreCommentsButton' -and
        $loadComments.GetAttribute('Click') -eq 'LoadMoreComments_Click' -and
        $loadComments.GetAttribute('Visibility') -eq 'Collapsed' -and
        $loadComments.GetAttribute('IsEnabled') -eq 'False') 'Comment paging action sits below the list and starts hidden and disabled'
$commentCode = [IO.File]::ReadAllText((Join-Path $root 'Views\VideoPage.xaml.cs'))
Assert ($commentCode.Contains('if (_commentsLoading || !_commentsHasMore') -and
        $commentCode.Contains('LoadMoreCommentsButton.IsEnabled = false') -and
        $commentCode.Contains('SetText(LoadMoreCommentsButton, ContentControl.ContentProperty, "Retry loading comments")')) 'Comment paging prevents concurrent loads and exposes retry after failure'

[xml]$subsLayout = [IO.File]::ReadAllText((Join-Path $root 'Views\SubsPage.xaml'))
$subsList = $subsLayout.SelectSingleNode('//*[local-name()="ListBox" and @*[local-name()="Name"]="SubscriptionsList"]')
$wrap = $subsList.SelectSingleNode('.//*[local-name()="WrapPanel"]')
$card = $subsList.SelectSingleNode('.//*[local-name()="DataTemplate"]//*[local-name()="Border"]')
$cardButtons = @($card.SelectNodes('.//*[local-name()="Button"]') | ForEach-Object { Get-LocSource $_.GetAttribute('Content') })
Assert ($null -ne $wrap -and $cardButtons -join ',' -eq 'Open channel,Unsubscribe') 'Subscription cards use a WrapPanel and keep both actions on each card'
$subsAvatar = $card.SelectSingleNode('.//*[local-name()="Image"]')
$lastCardButton = @($card.SelectNodes('.//*[local-name()="Button"]') | Where-Object { (Get-LocSource $_.GetAttribute('Content')) -eq 'Unsubscribe' } | Select-Object -First 1)
Assert ($subsAvatar.GetAttribute('Width') -eq '80' -and $subsAvatar.GetAttribute('Height') -eq '80' -and
        $lastCardButton.ParentNode.LocalName -eq 'StackPanel') 'Subscription avatar and actions stay grouped in the card layout'
$settings = [IO.File]::ReadAllText((Join-Path $root 'Views\SettingsPage.xaml'))
$settingsCode = [IO.File]::ReadAllText((Join-Path $root 'Views\SettingsPage.xaml.cs'))
Assert ($settings.Contains('<ui:ToggleSwitch') -and $settingsCode.Contains('EnabledCheckBox.IsOn = _settings.IsEnabled') -and
        $settingsCode.Contains('_settings.IsEnabled = EnabledCheckBox.IsOn == true')) 'API enabled preference uses ToggleSwitch IsOn semantics for load and save'

[xml]$channelLayout = [IO.File]::ReadAllText((Join-Path $root 'Views\ChannelPage.xaml'))
$uploadFilters = $channelLayout.SelectSingleNode('//*[local-name()="TabControl" and @*[local-name()="Name"]="UploadFilters"]')
$filterLabels = @($uploadFilters.SelectNodes('./*[local-name()="TabItem"]') | ForEach-Object { Get-LocSource $_.GetAttribute('Header') })
Assert ($filterLabels -join ',' -eq 'All uploads,Videos,Shorts') 'Channel provides separate All uploads, Videos and Shorts tabs'
$channelTabHeaders = @($channelLayout.SelectSingleNode('//*[local-name()="TabControl" and @*[local-name()="Name"]="ChannelTabs"]').SelectNodes('./*[local-name()="TabItem"]') | ForEach-Object { Get-LocSource $_.GetAttribute('Header') })
Assert ($channelTabHeaders -contains 'Playlists' -and $channelTabHeaders -contains 'Posts') 'Channel exposes creator Playlists and Posts tabs'
$playlistCatalog = $channelLayout.SelectSingleNode('//*[local-name()="ListBox" and @*[local-name()="Name"]="PlaylistsList"]')
$playlistThumbnail = $playlistCatalog.SelectSingleNode('.//*[local-name()="Image" and contains(@Source,"ThumbnailUrl")]')
Assert ($null -ne $playlistThumbnail -and $playlistThumbnail.GetAttribute('Source').Contains('BoundedImageConverter') -and
        $playlistThumbnail.GetAttribute('Source').Contains('ConverterParameter=280') -and
        $playlistCatalog.GetAttribute('VirtualizingPanel.VirtualizationMode') -eq 'Recycling') 'Creator catalog recycles rows and bounds playlist thumbnail decoding'
$playlistCount = @($playlistCatalog.SelectNodes('.//*[local-name()="TextBlock"]') | Where-Object {
    $runs = @($_.SelectNodes('./*[local-name()="Run"]'))
    @($runs | Where-Object { $_.GetAttribute('Text') -eq '{Binding ItemCount}' }).Count -gt 0 -and
    @($runs | Where-Object { (Get-LocSource $_.GetAttribute('Text')) -eq 'videos' }).Count -gt 0
} | Select-Object -First 1)
Assert ($null -ne $playlistCount) 'Creator catalog exposes the reported playlist item count and localized videos label'
$remotePlaylistPath = Join-Path $root 'Views\RemotePlaylistPage.xaml'
[xml]$remotePlaylistLayout = [IO.File]::ReadAllText($remotePlaylistPath)
$remoteVideos = $remotePlaylistLayout.SelectSingleNode('//*[local-name()="ListBox" and @*[local-name()="Name"]="VideosList"]')
$remoteThumbnail = $remoteVideos.SelectSingleNode('.//*[local-name()="Image" and contains(@Source,"ThumbnailUrl")]')
$remoteLayoutText = $remotePlaylistLayout.OuterXml
Assert ($remoteVideos.GetAttribute('VirtualizingPanel.VirtualizationMode') -eq 'Recycling' -and
        $null -ne $remoteThumbnail -and $remoteThumbnail.GetAttribute('Source').Contains('ConverterParameter=280')) 'Remote playlist viewer uses recycling and bounded video thumbnails'
Assert ($remoteLayoutText.Contains('Playback queues the videos loaded so far') -and $remoteLayoutText.Contains('Load more videos')) 'Remote playlist viewer explains loaded-video queue and one-page loading'
$channelCode = [IO.File]::ReadAllText((Join-Path $root 'Views\ChannelPage.xaml.cs'))
Assert ($channelCode.Contains('new ListCollectionView(_videos)') -and
        $channelCode.Contains('_videosView = new ListCollectionView(_videos)') -and
        $channelCode.Contains('_shortsView = new ListCollectionView(_videos)') -and
        $channelCode.Contains('VideosList.ItemsSource = _allUploadsView')) 'Channel uses independent views and defaults to All uploads'

# Exercise the compiled viewport panel using a harmless stand-in for the native host.
$assembly = [Reflection.Assembly]::LoadFrom($AssemblyPath)
$channelPage = [Activator]::CreateInstance($assembly.GetType('uYouWin.Views.ChannelPage', $true), [object[]]@('UCtest'))
$compiledPlaylistItems = $channelPage.GetType().GetField('_playlists', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($channelPage)
$compiledPlaylistList = $channelPage.GetType().GetField('PlaylistsList', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($channelPage)
$remotePlaylistPageType = $assembly.GetType('uYouWin.Views.RemotePlaylistPage', $true)
Assert ($null -ne $compiledPlaylistItems -and $compiledPlaylistItems.Count -eq 0 -and
        [object]::ReferenceEquals($compiledPlaylistList.ItemsSource, $compiledPlaylistItems)) 'Compiled ChannelPage binds its creator catalog to the dedicated playlist collection'
$remotePlaylist = [Activator]::CreateInstance($assembly.GetType('uYouWin.Models.RemotePlaylist', $true))
$remotePlaylist.Id = 'PLfixture'; $remotePlaylist.Title = 'Fixture playlist'; $remotePlaylist.ChannelTitle = 'Fixture owner'
$compiledRemotePage = [Activator]::CreateInstance($remotePlaylistPageType, [object[]]@($remotePlaylist))
$compiledRemoteList = $compiledRemotePage.GetType().GetField('VideosList', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($compiledRemotePage)
Assert ($null -ne $compiledRemoteList -and $compiledRemoteList.Items.Count -eq 0) 'Compiled remote playlist viewer initializes its loaded-video list without fetching every page'
$uploads = $channelPage.GetType().GetField('_videos', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($channelPage)
$videoType = $assembly.GetType('uYouWin.Models.Video', $true)
$knownShort = [Activator]::CreateInstance($videoType); $knownShort.Id = 'short'; $knownShort.EmbedWidth = 240; $knownShort.EmbedHeight = 400; $knownShort.Duration = 300
$knownVideo = [Activator]::CreateInstance($videoType); $knownVideo.Id = 'video'; $knownVideo.EmbedWidth = 640; $knownVideo.EmbedHeight = 360; $knownVideo.Duration = 120
$unknownVideo = [Activator]::CreateInstance($videoType); $unknownVideo.Id = 'unknown'
$uploads.Add($knownShort); $uploads.Add($knownVideo); $uploads.Add($unknownVideo)
$allView = $channelPage.GetType().GetField('_allUploadsView', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($channelPage)
$videosView = $channelPage.GetType().GetField('_videosView', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($channelPage)
$shortsView = $channelPage.GetType().GetField('_shortsView', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($channelPage)
Assert ($allView.Count -eq 3 -and $videosView.Count -eq 1 -and $videosView.GetItemAt(0).Id -eq 'video' -and
        $shortsView.Count -eq 1 -and $shortsView.GetItemAt(0).Id -eq 'short') 'Channel views filter known Videos and Shorts while All retains unknown metadata'
$filterControl = $channelPage.GetType().GetField('UploadFilters', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($channelPage)
$channelList = $channelPage.GetType().GetField('VideosList', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($channelPage)
$filterControl.SelectedIndex = 1
Assert ([object]::ReferenceEquals($channelList.ItemsSource, $videosView)) 'Selecting Videos switches to its independent collection view'
$filterControl.SelectedIndex = 2
Assert ([object]::ReferenceEquals($channelList.ItemsSource, $shortsView)) 'Selecting Shorts switches to its independent collection view'
$filterControl.SelectedIndex = 0
Assert ([object]::ReferenceEquals($channelList.ItemsSource, $allView) -and $allView.Count -eq 3) 'Selecting All uploads restores every row including unknown metadata'
[xml]$layoutDocument = $video.CloneNode($true)
$layout = $layoutDocument.SelectSingleNode('//*[local-name()="Grid" and @*[local-name()="Name"]="PageLayout"]')
$layout.SetAttribute('xmlns:local', 'clr-namespace:uYouWin.Views;assembly=uYouWin')
$layout.RemoveAttribute('Background')
foreach ($node in @($layout.SelectNodes('./*[local-name()="ScrollViewer"]'))) { [void]$layout.RemoveChild($node) }
$viewport = $layout.SelectSingleNode('./*[local-name()="Grid"]')
foreach ($attribute in @('MouseMove','MouseLeave','MouseLeftButtonDown','SizeChanged')) { $viewport.RemoveAttribute($attribute) }
foreach ($node in @($viewport.SelectNodes('./*[local-name()="Popup"]'))) { [void]$viewport.RemoveChild($node) }
$native = $viewport.SelectSingleNode('.//*[local-name()="VideoViewport"]')
$standIn = $layoutDocument.CreateElement('Border', 'http://schemas.microsoft.com/winfx/2006/xaml/presentation')
[void]$standIn.SetAttribute('Name', $xamlNs, 'VideoPlayerElement')
[void]$native.AppendChild($standIn)
$markup = $layout.OuterXml.Replace('clr-namespace:uYouWin.Views"', 'clr-namespace:uYouWin.Views;assembly=uYouWin"')
$grid = [Windows.Markup.XamlReader]::Parse($markup)
foreach ($size in @(@(640,480), @(1280,720), @(800,600), @(3840,2160))) {
    $grid.Measure([Windows.Size]::new($size[0], $size[1]))
    $grid.Arrange([Windows.Rect]::new(0,0,$size[0],$size[1]))
    $grid.UpdateLayout()
    $frame = $grid.FindName('RootGrid')
    $playerHost = $grid.FindName('VideoPlayerElement')
    Assert ([Math]::Abs($frame.ActualHeight - $size[1] * 2 / 3) -lt 1) ('Non-fullscreen frame stays in its allocated row at ' + ($size -join 'x'))
    Assert ([Math]::Abs($playerHost.ActualHeight - $frame.ActualHeight) -lt 1 -and
            [Math]::Abs($playerHost.ActualWidth - $frame.ActualWidth) -lt 1) 'Host dimensions match the measured frame'
}

# Instantiate the compiled HomePage, populate its real results list, and
# realize a null-thumbnail item to catch UriSource binding regressions.
$application = $null
$homePage = $null
$homeWindow = $null
$overlayWindow = $null
$tabWindow = $null
try {
    # Instantiate the compiled player overlay as a real WPF Window so the
    # quality popup's named controls and lifecycle can be checked at runtime.
    $application = [Activator]::CreateInstance($assembly.GetType('uYouWin.App', $true))
    $application.ShutdownMode = [Windows.ShutdownMode]::OnExplicitShutdown
    [Windows.Application]::ResourceAssembly = $assembly
    $tabStylesUri = [Uri]::new('/uYouWin;component/Resources/TabStyles.xaml', [UriKind]::Relative)
    $tabStyles = [Windows.Application]::LoadComponent($tabStylesUri)
    [void]$application.Resources.MergedDictionaries.Add($tabStyles)
    foreach ($styleKey in @('PrimaryPageTabControlStyle','SecondaryPageTabControlStyle','PrimaryPageTabItemStyle','SecondaryPageTabItemStyle')) {
        Assert ($null -ne $tabStyles[$styleKey]) ('Compiled tab dictionary provides ' + $styleKey)
    }
    $tabRoot = New-Object Windows.Controls.StackPanel
    $primaryTabs = New-Object Windows.Controls.TabControl
    $primaryTabs.Style = $tabStyles['PrimaryPageTabControlStyle']
    $primaryTabs.Width = 270; $primaryTabs.Height = 210
    foreach ($header in @('Primary One','Primary Two','Primary Three','Primary Four','Primary Five')) {
        $tab = New-Object Windows.Controls.TabItem
        $tab.Header = $header
        $tab.Content = New-Object Windows.Controls.TextBlock
        $tab.Content.Text = 'Primary content'
        [void]$primaryTabs.Items.Add($tab)
    }
    $secondaryTabs = New-Object Windows.Controls.TabControl
    $secondaryTabs.Style = $tabStyles['SecondaryPageTabControlStyle']
    $secondaryTabs.Width = 270; $secondaryTabs.Height = 150
    foreach ($header in @('Secondary One','Secondary Two')) {
        $tab = New-Object Windows.Controls.TabItem
        $tab.Header = $header
        $tab.Content = New-Object Windows.Controls.TextBlock
        $tab.Content.Text = 'Secondary content'
        [void]$secondaryTabs.Items.Add($tab)
    }
    [void]$tabRoot.Children.Add($primaryTabs); [void]$tabRoot.Children.Add($secondaryTabs)
    $tabWindow = New-Object Windows.Window
    $tabWindow.ShowInTaskbar = $false; $tabWindow.ShowActivated = $false
    $tabWindow.Left = -2000; $tabWindow.Top = -2000; $tabWindow.Width = 300; $tabWindow.Height = 400
    $modernWpfAssembly = [Reflection.Assembly]::LoadFrom((Join-Path $bin 'ModernWpf.dll'))
    foreach ($themeTypeName in @('ModernWpf.ThemeResources','ModernWpf.Controls.XamlControlsResources')) {
        $themeType = $modernWpfAssembly.GetType($themeTypeName, $true)
        [void]$tabWindow.Resources.MergedDictionaries.Add([Activator]::CreateInstance($themeType))
    }
    $tabWindow.Content = $tabRoot; $tabWindow.Show()
    $tabWindow.Dispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::ApplicationIdle)
    $tabWindow.UpdateLayout()
    Assert ($primaryTabs.Background -is [Windows.Media.SolidColorBrush] -and $primaryTabs.Background.Color.A -eq 0 -and
            $primaryTabs.BorderThickness.Left -eq 0 -and $primaryTabs.BorderThickness.Top -eq 0 -and
            $primaryTabs.BorderThickness.Right -eq 0 -and $primaryTabs.BorderThickness.Bottom -eq 0 -and
            $secondaryTabs.Background -is [Windows.Media.SolidColorBrush] -and $secondaryTabs.Background.Color.A -eq 0 -and
            $secondaryTabs.BorderThickness.Left -eq 0 -and $secondaryTabs.BorderThickness.Top -eq 0 -and
            $secondaryTabs.BorderThickness.Right -eq 0 -and $secondaryTabs.BorderThickness.Bottom -eq 0) 'Compiled primary and secondary tab controls have transparent, outline-free surfaces'
    [void]$primaryTabs.ApplyTemplate(); [void]$secondaryTabs.ApplyTemplate()
    $primaryHeaderItem = $primaryTabs.ItemContainerGenerator.ContainerFromIndex(0)
    $secondaryHeaderItem = $secondaryTabs.ItemContainerGenerator.ContainerFromIndex(0)
    $headerPresenter = $primaryHeaderItem.Template.FindName('HeaderPresenter', $primaryHeaderItem)
    $secondaryHeaderPresenter = $secondaryHeaderItem.Template.FindName('HeaderPresenter', $secondaryHeaderItem)
    $primaryHeaderText = Find-VisualType $headerPresenter ([Windows.Controls.TextBlock])
    $secondaryHeaderText = Find-VisualType $secondaryHeaderPresenter ([Windows.Controls.TextBlock])
    Assert ($null -ne $primaryHeaderText -and $primaryHeaderText.FontSize -eq 20 -and
            $null -ne $secondaryHeaderText -and $secondaryHeaderText.FontSize -eq 14) 'Rendered primary and secondary header text uses 20 and 14 pixels'
    Assert ($null -ne $primaryHeaderItem.FocusVisualStyle -and $headerPresenter.RecognizesAccessKey -and
            $secondaryHeaderPresenter.RecognizesAccessKey) 'Tab headers retain a dedicated keyboard focus cue and access-key recognition'
    $tabPanel = Find-VisualType $primaryTabs ([Windows.Controls.Primitives.TabPanel])
    $headerRows = @()
    foreach ($tabIndex in 0..4) {
        $headerItem = $primaryTabs.ItemContainerGenerator.ContainerFromIndex($tabIndex)
        $origin = $headerItem.TransformToAncestor($tabPanel).Transform([Windows.Point]::new(0,0))
        $headerRows += [Math]::Round($origin.Y, 1)
        Assert (($origin.X + $headerItem.ActualWidth) -le ($tabPanel.ActualWidth + 1)) ('Narrow tab header ' + $tabIndex + ' stays within the native TabPanel width')
    }
    Assert (@($headerRows | Select-Object -Unique).Count -gt 1) 'Native TabPanel wraps primary headers into multiple rows at narrow width'
    $primaryHost = $primaryTabs.Template.FindName('PART_SelectedContentHost', $primaryTabs)
    $secondaryHost = $secondaryTabs.Template.FindName('PART_SelectedContentHost', $secondaryTabs)
    Assert ($null -ne $primaryHost -and $null -ne $secondaryHost -and
            $primaryHost.Content.FontSize -eq 14 -and $primaryHost.Content.FontWeight -eq [Windows.FontWeights]::Normal -and
            $secondaryHost.Content.FontSize -eq 14 -and $secondaryHost.Content.FontWeight -eq [Windows.FontWeights]::Normal -and
            $primaryHost.VerticalAlignment -eq [Windows.VerticalAlignment]::Stretch -and
            $secondaryHost.VerticalAlignment -eq [Windows.VerticalAlignment]::Stretch) 'Selected content stays normal-weight 14 pixel text with stretched content alignment'
    $firstPrimary = $primaryTabs.ItemContainerGenerator.ContainerFromIndex(0)
    $secondPrimary = $primaryTabs.ItemContainerGenerator.ContainerFromIndex(1)
    [void]$firstPrimary.ApplyTemplate(); [void]$secondPrimary.ApplyTemplate()
    $primaryItemTemplate = $firstPrimary.Template
    $firstUnderline = $primaryItemTemplate.FindName('Underline', $firstPrimary)
    $secondUnderline = $secondPrimary.Template.FindName('Underline', $secondPrimary)
    Assert ($firstUnderline.Visibility -eq [Windows.Visibility]::Visible -and
            $null -ne $firstUnderline.Background -and $firstUnderline.Background.Opacity -gt 0 -and
            $secondUnderline.Visibility -eq [Windows.Visibility]::Collapsed) 'Visible selected primary tab has a resolved accent underline; other tabs do not'
    $primaryTabs.SelectedIndex = 1
    $tabWindow.UpdateLayout()
    Assert ($primaryTabs.SelectedItem.Content.Text -eq 'Primary content' -and
            $primaryTabs.Template.FindName('PART_SelectedContentHost', $primaryTabs).Content -eq $primaryTabs.SelectedItem.Content -and
            $secondPrimary.Template.FindName('Underline', $secondPrimary).Visibility -eq [Windows.Visibility]::Visible) 'Changing selection updates the native selected-content host and underline'
    $disabledTab = $primaryTabs.ItemContainerGenerator.ContainerFromIndex(4)
    $disabledTab.IsEnabled = $false
    $tabWindow.UpdateLayout()
    Assert (!$disabledTab.IsEnabled -and [Math]::Abs($disabledTab.Opacity - 0.55) -lt 0.01) 'Disabled native tab is unavailable and visibly dimmed'
    $tabWindow.Close()
    # App startup is deliberately not run by this fixture; provide the one
    # static style needed while XAML builds the actual overlay visual tree.
    $iconStyle = New-Object Windows.Style
    $iconStyle.TargetType = [Windows.Controls.Button]
    $application.Resources.Add('VideoIconButtonStyle', $iconStyle)
    $overlayWindow = [Activator]::CreateInstance($assembly.GetType('uYouWin.Views.FullScreenOverlayWindow', $true))
    $runtimeQualityButton = $overlayWindow.FindName('QualityButton')
    $runtimeQualityPopup = $overlayWindow.FindName('QualityPopup')
    $runtimeVideoQuality = $overlayWindow.FindName('VideoQualityComboBox')
    $runtimeAudioQuality = $overlayWindow.FindName('AudioQualityComboBox')
    $runtimeApply = $overlayWindow.FindName('ApplyQualityButton')
    Assert ($null -ne $runtimeQualityButton -and $null -ne $runtimeQualityPopup -and
            $null -ne $runtimeVideoQuality -and $null -ne $runtimeAudioQuality -and $null -ne $runtimeApply -and
            $runtimeVideoQuality.Items.Count -eq 6 -and $runtimeAudioQuality.Items.Count -eq 2 -and
            $runtimeQualityPopup.PlacementTarget -eq $runtimeQualityButton) 'Compiled overlay instantiates the quality gear, selectors and popup Apply target'
    $runtimeQualityPopup.IsOpen = $true
    $overlayWindow.Detach()
    Assert (!$runtimeQualityPopup.IsOpen -and !$overlayWindow.FindName('LoadingRing').IsActive -and
            $overlayWindow.FindName('LoadingIndicator').Visibility -eq [Windows.Visibility]::Collapsed) 'Detaching the actual overlay closes the quality popup and deactivates loading feedback'

    $pngPath = 'pack://application:,,,/uYouWin;component/Assets/icons/play.png'
    $homePage = [Activator]::CreateInstance($assembly.GetType('uYouWin.Views.HomePage', $true))
    $homePage.GetType().GetField('_initialized', [Reflection.BindingFlags]'Instance,NonPublic').SetValue($homePage, $true)
    $list = $homePage.GetType().GetField('ResultsListBox', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($homePage)
    $videoType = $assembly.GetType('uYouWin.Models.Video', $true)
    for ($index = 0; $index -lt 500; $index++) {
        $item = [Activator]::CreateInstance($videoType)
        $item.Id = 'synthetic-' + $index
        $item.Title = 'Synthetic video ' + $index
        switch ($index) {
            0 { $item.ThumbnailUrl = $null }
            1 { $item.ThumbnailUrl = '' }
            2 { $item.ThumbnailUrl = 'javascript:invalid' }
            3 { $item.ThumbnailUrl = $pngPath }
            default { $item.ThumbnailUrl = $null }
        }
        $homePage.DataContext.Videos.Add($item)
    }
    $panel = $list.ItemsPanel.LoadContent()
    Assert ($list.Items.Count -eq 500 -and $panel -is [Windows.Controls.VirtualizingStackPanel] -and
            [Windows.Controls.VirtualizingPanel]::GetIsVirtualizing($list) -and
            [Windows.Controls.VirtualizingPanel]::GetVirtualizationMode($list) -eq [Windows.Controls.VirtualizationMode]::Recycling) 'Compiled HomePage configures a recycling virtualizing panel for 500 results'
    $templateHost = New-Object Windows.Controls.StackPanel
    for ($index = 0; $index -lt 4; $index++) {
        $templateRoot = $list.ItemTemplate.LoadContent()
        $templateRoot.DataContext = $homePage.DataContext.Videos[$index]
        [void]$templateHost.Children.Add($templateRoot)
    }
    $homeWindow = New-Object Windows.Window
    $homeWindow.ShowInTaskbar = $false
    $homeWindow.ShowActivated = $false
    $homeWindow.Left = -2000
    $homeWindow.Top = -2000
    $homeWindow.Width = 1024
    $homeWindow.Height = 768
    $homeWindow.Content = $templateHost
    $homeWindow.Show()
    $homeWindow.Dispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::ApplicationIdle)
    $homeWindow.UpdateLayout()
    foreach ($index in @(0,1,2)) {
        $image = Find-Image $templateHost.Children[$index]
        Assert ($null -ne $image -and $null -eq $image.Source) ('Compiled HomePage template safely suppresses null/empty/unsupported thumbnail URI at item ' + $index)
    }
    $validImage = Find-Image $templateHost.Children[3]
    Assert ($null -ne $validImage.Source -and $validImage.Source.DecodePixelWidth -eq 440) 'Compiled HomePage decodes a local thumbnail at its bounded width'

    $subsPage = [Activator]::CreateInstance($assembly.GetType('uYouWin.Views.SubsPage', $true))
    $historyPage = [Activator]::CreateInstance($assembly.GetType('uYouWin.Views.HistoryPage', $true))

    # Exercise the real sorting methods and selection controls on unloaded pages.
    # Typed generic lists keep reflection assignments identical to the C# fields.
    $flags = [Reflection.BindingFlags]'Instance,NonPublic'
    $historyPageType = $historyPage.GetType()
    $historyEntryType = $assembly.GetType('uYouWin.Models.HistoryEntry', $true)
    $searchEntryType = $assembly.GetType('uYouWin.Models.SearchHistoryEntry', $true)
    $watchListType = [System.Collections.Generic.List``1].MakeGenericType($historyEntryType)
    $searchListType = [System.Collections.Generic.List``1].MakeGenericType($searchEntryType)
    $watchSource = [Activator]::CreateInstance($watchListType)
    foreach ($row in @(@('z1','same',3), @('z2','SAME',2), @('a','Alpha',1))) {
        $entry = [Activator]::CreateInstance($historyEntryType)
        $entry.VideoId = $row[0]; $entry.Title = $row[1]; $entry.WatchedAt = [DateTime]::new(2026,1,[int]$row[2])
        $watchSource.Add($entry)
    }
    $searchSource = [Activator]::CreateInstance($searchListType)
    foreach ($row in @(@('z','Beta',3), @('a','alpha',2), @('b','ALPHA',1))) {
        $entry = [Activator]::CreateInstance($searchEntryType)
        $entry.Query = $row[1]; $entry.SearchedAt = [DateTime]::new(2026,2,[int]$row[2])
        $searchSource.Add($entry)
    }
    $historyPageType.GetField('_watchHistory', $flags).SetValue($historyPage, $watchSource)
    $historyPageType.GetField('_searchHistory', $flags).SetValue($historyPage, $searchSource)
    $historySort = $historyPage.FindName('HistorySortComboBox')
    Assert ($null -ne $historySort) 'Compiled HistoryPage exposes its sort ComboBox'
    if ($null -ne $historySort) {
        $applyHistorySort = $historyPageType.GetMethod('ApplyHistorySort', $flags)
        $selectedHistoryEntry = $watchSource[0]
        foreach ($choice in @(@('newest','z1,z2,a'), @('oldest','a,z2,z1'), @('title-asc','a,z1,z2'), @('title-desc','z1,z2,a'))) {
            Set-SortMode $historySort ([string]$choice[0])
            $applyHistorySort.Invoke($historyPage, @())
            $actual = @($historyPage.FindName('WatchList').Items | ForEach-Object { $_.VideoId }) -join ','
            Assert ($actual -eq $choice[1]) ('History watch sorting follows ' + $choice[0] + ' with stable equal keys')
            if ($choice[0] -eq 'newest') { $historyPage.FindName('WatchList').SelectedItem = $selectedHistoryEntry }
        }
        Assert ([object]::ReferenceEquals($historyPage.FindName('WatchList').SelectedItem, $selectedHistoryEntry)) 'History sorting preserves the selected watch entry'
        foreach ($choice in @(@('newest','Beta,alpha,ALPHA'), @('oldest','ALPHA,alpha,Beta'), @('title-asc','alpha,ALPHA,Beta'), @('title-desc','Beta,alpha,ALPHA'))) {
            Set-SortMode $historySort ([string]$choice[0])
            $applyHistorySort.Invoke($historyPage, @())
            $actual = @($historyPage.FindName('SearchList').Items | ForEach-Object { $_.Query }) -join ','
            Assert ($actual -eq $choice[1]) ('History search sorting follows ' + $choice[0] + ' with stable equal keys')
        }
        Assert (($watchSource | ForEach-Object { $_.VideoId }) -join ',' -eq 'z1,z2,a' -and
            ($searchSource | ForEach-Object { $_.Query }) -join ',' -eq 'Beta,alpha,ALPHA') 'History sorting leaves cached source lists unchanged'
        $historyPageType.GetField('_watchHistory', $flags).SetValue($historyPage, [Activator]::CreateInstance($watchListType))
        $historySort.SelectedIndex = -1
        $applyHistorySort.Invoke($historyPage, @())
        Assert ($historyPage.FindName('WatchList').Items.Count -eq 0) 'History sorting safely handles an empty source'
    }

    $playlistPage = [Activator]::CreateInstance($assembly.GetType('uYouWin.Views.PlaylistPage', $true))
    $playlistPageType = $playlistPage.GetType()
    $playlistSourceCode = [IO.File]::ReadAllText((Join-Path $root 'Views\PlaylistPage.xaml.cs'))
    Assert ($playlistSourceCode.Contains('VideosList.Items.Cast<Models.Video>().ToList()')) 'Playlist playback queue uses the displayed video order'
    $playlistModelType = $assembly.GetType('uYouWin.Models.Playlist', $true)
    $videoModelType = $assembly.GetType('uYouWin.Models.Video', $true)
    $playlistListType = [System.Collections.Generic.List``1].MakeGenericType($playlistModelType)
    $playlistsSource = [Activator]::CreateInstance($playlistListType)
    foreach ($row in @(@('p2','beta'), @('p1','Alpha'), @('p3','ALPHA'))) {
        $playlist = [Activator]::CreateInstance($playlistModelType)
        $playlist.Id = $row[0]; $playlist.Title = $row[1]
        foreach ($videoRow in @(@('v2','beta','Zed'), @('v1','Alpha','alpha'), @('v3','ALPHA','ALPHA'))) {
            $playlistVideo = [Activator]::CreateInstance($videoModelType)
            $playlistVideo.Id = $videoRow[0]; $playlistVideo.Title = $videoRow[1]; $playlistVideo.ChannelTitle = $videoRow[2]
            $playlist.Videos.Add($playlistVideo); $playlist.VideoIds.Add($playlistVideo.Id)
        }
        $playlistsSource.Add($playlist)
    }
    $playlistPageType.GetField('_playlists', $flags).SetValue($playlistPage, $playlistsSource)
    $playlistSort = $playlistPage.FindName('PlaylistSortComboBox')
    $videoSort = $playlistPage.FindName('VideoSortComboBox')
    Assert ($null -ne $playlistSort -and $null -ne $videoSort) 'Compiled PlaylistPage exposes both sort ComboBoxes'
    if ($null -ne $playlistSort -and $null -ne $videoSort) {
        $applyPlaylistSort = $playlistPageType.GetMethod('ApplyPlaylistSort', $flags)
        $applyPlaylistSort.Invoke($playlistPage, @($null))
        foreach ($choice in @(@('saved','p2,p1,p3'), @('name-asc','p1,p3,p2'), @('name-desc','p2,p1,p3'))) {
            Set-SortMode $playlistSort ([string]$choice[0]); $applyPlaylistSort.Invoke($playlistPage, @($null))
            $actual = @($playlistPage.FindName('PlaylistsList').Items | ForEach-Object { $_.Id }) -join ','
            Assert ($actual -eq $choice[1]) ('Playlist sorting follows ' + $choice[0] + ' with stable equal keys')
        }
        $playlistControl = $playlistPage.FindName('PlaylistsList')
        $playlistControl.SelectedItem = $playlistsSource[0]
        $nameBox = $playlistPage.FindName('PlaylistName')
        $nameBox.Text = 'unsaved edit'
        Set-SortMode $playlistSort 'name-asc'
        $applyPlaylistSort.Invoke($playlistPage, @($null))
        Assert ($playlistControl.SelectedItem.Id -eq 'p2' -and $nameBox.Text -eq 'unsaved edit') 'Playlist name sorting preserves selection and unsaved name text'
        $playlistControl.SelectedItem = $playlistsSource[0]
        $selectedPlaylist = $playlistControl.SelectedItem
        $selectedVideo = $selectedPlaylist.Videos[0]
        $playlistPage.FindName('VideosList').SelectedItem = $selectedVideo
        Set-SortMode $playlistSort 'saved'; $applyPlaylistSort.Invoke($playlistPage, @($null))
        $videoRows = @(@('saved','v2,v1,v3'), @('title-asc','v1,v3,v2'), @('title-desc','v2,v1,v3'), @('channel-asc','v1,v3,v2'), @('channel-desc','v2,v1,v3'))
        foreach ($choice in $videoRows) {
            Set-SortMode $videoSort ([string]$choice[0])
            $playlistPageType.GetMethod('ApplyVideoSort', $flags).Invoke($playlistPage, @())
            $actual = @($playlistPage.FindName('VideosList').Items | ForEach-Object { $_.Id }) -join ','
            Assert ($actual -eq $choice[1]) ('Playlist video sorting follows ' + $choice[0] + ' with stable equal keys')
            if ($choice[0] -ne 'saved') {
                Assert (!$playlistPage.FindName('MoveUpButton').IsEnabled -and !$playlistPage.FindName('MoveDownButton').IsEnabled) 'Manual move buttons are disabled while videos are sorted'
            }
        }
        Assert ([object]::ReferenceEquals($playlistControl.SelectedItem, $selectedPlaylist) -and
            [object]::ReferenceEquals($playlistPage.FindName('VideosList').SelectedItem, $selectedVideo)) 'Sorting retains selected playlist and video'
        foreach ($playlist in $playlistsSource) {
            Assert (($playlist.Videos | ForEach-Object { $_.Id }) -join ',' -eq 'v2,v1,v3' -and
                ($playlist.VideoIds -join ',') -eq 'v2,v1,v3') 'Display sorting leaves saved video and ID order unchanged'
        }
        Assert (($playlistsSource | ForEach-Object { $_.Id }) -join ',' -eq 'p2,p1,p3') 'Playlist sorting leaves cached source order unchanged'
        $playlistPageType.GetField('_playlists', $flags).SetValue($playlistPage, [Activator]::CreateInstance($playlistListType))
        $applyPlaylistSort.Invoke($playlistPage, @($null))
        Assert ($playlistPage.FindName('PlaylistsList').Items.Count -eq 0) 'Playlist sorting safely handles an empty source'
    }
    $cases = @(
        @{ List = $subsPage.FindName('SubscriptionsList'); Type = 'uYouWin.Models.Subscription'; Width = 160 },
        @{ List = $historyPage.FindName('WatchList'); Type = 'uYouWin.Models.HistoryEntry'; Width = 280 }
    )
    foreach ($case in $cases) {
        $model = [Activator]::CreateInstance($assembly.GetType($case.Type, $true))
        foreach ($source in @($null, $pngPath)) {
            $model.ThumbnailUrl = $source
            $rootNode = $case.List.ItemTemplate.LoadContent()
            $rootNode.DataContext = $model
            [void]$templateHost.Children.Add($rootNode)
            $homeWindow.UpdateLayout()
            $thumbnail = Find-Image $rootNode
            Assert ($null -ne $thumbnail) ($case.Type + ' template has an image')
            if ($null -eq $source) {
                Assert ($null -eq $thumbnail.Source) ($case.Type + ' template accepts missing image URL')
            } else {
                Assert ($null -ne $thumbnail.Source -and $thumbnail.Source.DecodePixelWidth -eq $case.Width) ($case.Type + ' template decodes local image at bounded width')
            }
            $thumbnail.Source = $null
            [void]$templateHost.Children.Remove($rootNode)
        }
    }
    $historyType = $assembly.GetType('uYouWin.Models.HistoryEntry', $true)
    $historyEntry = [Activator]::CreateInstance($historyType)
    $fallback = $historyPage.GetType().GetMethod('GetHistoryThumbnailUrl', [Reflection.BindingFlags]'Static,NonPublic')
    $historyEntry.VideoId = 'abc_DEF-123'
    Assert ($fallback.Invoke($null, @($historyEntry)) -eq 'https://i.ytimg.com/vi/abc_DEF-123/mqdefault.jpg') 'Imported history derives a thumbnail from a valid video ID'
    $historyEntry.VideoId = '../bad'
    Assert ($null -eq $fallback.Invoke($null, @($historyEntry))) 'Invalid history video IDs do not form image URLs'
    $historyEntry.ThumbnailUrl = 'https://example.test/existing.jpg'
    Assert ($fallback.Invoke($null, @($historyEntry)) -eq $historyEntry.ThumbnailUrl) 'Existing history thumbnail URL is preserved'
}
finally {
    if ($templateHost) {
        foreach ($child in $templateHost.Children) {
            $image = Find-Image $child
            if ($image) { $image.Source = $null }
        }
        $templateHost.Children.Clear()
    }
    if ($homeWindow) { $homeWindow.Close() }
    if ($tabWindow) { $tabWindow.Close() }
    if ($overlayWindow) { $overlayWindow.Close() }
    if ($application) { $application.Shutdown() }
    $validImage = $null
    $image = $null
    $templateRoot = $null
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()
    [GC]::Collect()
}
Write-Output 'All presentation regression checks passed. Native video rendering still requires an interactive playback test.'
