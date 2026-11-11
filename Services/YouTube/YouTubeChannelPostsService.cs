using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using uYouWin.Models;

namespace uYouWin.Services.YouTube
{
    /// <summary>Best-effort anonymous public website reader, independent of Data API credentials.</summary>
    internal sealed class YouTubeChannelPostsService
    {
        private const int MaximumResponseBytes = 4 * 1024 * 1024;
        private const int MaximumTokenLength = 32 * 1024;
        private static readonly HttpClient SharedClient = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        });
        private readonly HttpClient _client;

        public YouTubeChannelPostsService() : this(SharedClient) { }

        public YouTubeChannelPostsService(HttpClient client)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
        }

        public async Task<ChannelPostPage> GetPostsPageAsync(
            string channelId, string pageToken, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(channelId))
                throw new ArgumentException("Channel ID cannot be empty.", nameof(channelId));

            JObject envelope = string.IsNullOrEmpty(pageToken) ? null : DecodeToken(channelId, pageToken);
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                CancellationToken token = timeout.Token;
                using (var request = new HttpRequestMessage(envelope == null ? HttpMethod.Get : HttpMethod.Post,
                    envelope == null
                        ? "https://www.youtube.com/channel/" + Uri.EscapeDataString(channelId) + "/posts"
                        : "https://www.youtube.com/youtubei/v1/browse?prettyPrint=false"))
                {
                    request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/130.0 Safari/537.36");
                    request.Headers.AcceptLanguage.ParseAdd("en-US,en;q=0.8");
                    if (envelope != null)
                        request.Content = new StringContent(new JObject
                        {
                            ["context"] = envelope["context"],
                            ["continuation"] = envelope["continuation"]
                        }.ToString(Formatting.None), Encoding.UTF8, "application/json");

                    using (HttpResponseMessage response = await _client.SendAsync(request,
                        HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                    {
                        response.EnsureSuccessStatusCode();
                        string content = await ReadBoundedAsync(response.Content, token).ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                        JObject data;
                        JObject context;
                        List<JToken> roots;
                        if (envelope == null)
                        {
                            data = ExtractInitialData(content);
                            context = ExtractContext(content);
                            JToken tabs = data["contents"]?["twoColumnBrowseResultsRenderer"]?["tabs"] ??
                                data["contents"]?["singleColumnBrowseResultsRenderer"]?["tabs"];
                            JToken selected = (tabs as JArray)?.Select(tab => tab["tabRenderer"])
                                .FirstOrDefault(tab => tab != null && (bool?)tab["selected"] == true && IsPostsTab(tab));
                            if (selected?["content"] == null)
                                throw new InvalidDataException("YouTube Posts page format was not recognized. Open the feed on YouTube.");
                            roots = new List<JToken> { selected["content"] };
                        }
                        else
                        {
                            data = JObject.Parse(content);
                            context = (JObject)envelope["context"];
                            roots = new List<JToken>();
                            foreach (string name in new[] { "onResponseReceivedEndpoints", "onResponseReceivedActions" })
                            {
                                foreach (JToken action in data[name] as JArray ?? new JArray())
                                {
                                    JToken append = action["appendContinuationItemsAction"];
                                    string target = (string)append?["targetId"];
                                    if (append?["continuationItems"] is JArray &&
                                        (string.IsNullOrEmpty(target) || target.IndexOf("backstage", StringComparison.OrdinalIgnoreCase) >= 0))
                                        roots.Add(append["continuationItems"]);
                                }
                            }
                            if (roots.Count == 0)
                                throw new InvalidDataException("YouTube Posts continuation format was not recognized.");
                        }

                        var page = new ChannelPostPage();
                        var ids = new HashSet<string>(StringComparer.Ordinal);
                        string continuation = null;
                        foreach (JToken root in roots)
                            ParseFeed(root, page.Posts, ids, ref continuation);
                        if (!string.IsNullOrWhiteSpace(continuation))
                        {
                            if (context == null)
                                throw new InvalidDataException("YouTube Posts continuation context was not recognized.");
                            page.NextPageToken = EncodeToken(channelId, continuation, context);
                        }
                        token.ThrowIfCancellationRequested();
                        return page;
                    }
                }
            }
        }

        private static bool IsPostsTab(JToken tab)
        {
            string url = (string)tab["endpoint"]?["commandMetadata"]?["webCommandMetadata"]?["url"];
            return url != null && (url.TrimEnd('/').EndsWith("/posts", StringComparison.OrdinalIgnoreCase) ||
                url.TrimEnd('/').EndsWith("/community", StringComparison.OrdinalIgnoreCase)) ||
                string.Equals((string)tab["title"], "Posts", StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<string> ReadBoundedAsync(HttpContent content, CancellationToken token)
        {
            if (content.Headers.ContentLength > MaximumResponseBytes)
                throw new InvalidDataException("YouTube Posts response exceeded the size limit.");
            using (Stream stream = await content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var buffer = new MemoryStream())
            {
                var bytes = new byte[16384];
                int count;
                while ((count = await stream.ReadAsync(bytes, 0, bytes.Length, token).ConfigureAwait(false)) > 0)
                {
                    if (buffer.Length + count > MaximumResponseBytes)
                        throw new InvalidDataException("YouTube Posts response exceeded the size limit.");
                    buffer.Write(bytes, 0, count);
                }
                return Encoding.UTF8.GetString(buffer.ToArray());
            }
        }

        private static JObject ExtractInitialData(string html)
        {
            Match match = Regex.Match(html, @"(?:var\s+)?ytInitialData\s*=\s*|window\s*\[\s*[""']ytInitialData[""']\s*\]\s*=\s*",
                RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
            if (!match.Success)
                throw new InvalidDataException("YouTube Posts initial data was not found. Open the feed on YouTube.");
            int start = match.Index + match.Length;
            if (start < html.Length && (html[start] == '\'' || html[start] == '"'))
                return JObject.Parse(DecodeJavaScriptString(html, start));
            return ReadObject(html, start);
        }

        private static JObject ReadObject(string text, int start)
        {
            using (var source = new StringReader(text.Substring(start)))
            using (var reader = new JsonTextReader(source) { MaxDepth = 100, DateParseHandling = DateParseHandling.None })
                return JObject.Load(reader);
        }

        // Decode only string literal escapes; never evaluate the page's JavaScript.
        private static string DecodeJavaScriptString(string source, int start)
        {
            char quote = source[start];
            var result = new StringBuilder();
            for (int index = start + 1; index < source.Length; index++)
            {
                char value = source[index];
                if (value == quote)
                    return result.ToString();
                if (value != '\\')
                {
                    result.Append(value);
                    continue;
                }
                if (++index >= source.Length)
                    break;
                value = source[index];
                if (value == 'x' || value == 'u')
                {
                    int digits = value == 'x' ? 2 : 4;
                    if (index + digits >= source.Length)
                        break;
                    int decoded;
                    if (!int.TryParse(source.Substring(index + 1, digits), NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture, out decoded))
                        throw new InvalidDataException("Invalid YouTube Posts string escape.");
                    result.Append((char)decoded);
                    index += digits;
                }
                else
                {
                    switch (value)
                    {
                        case 'n': result.Append('\n'); break;
                        case 'r': result.Append('\r'); break;
                        case 't': result.Append('\t'); break;
                        case 'b': result.Append('\b'); break;
                        case 'f': result.Append('\f'); break;
                        case '\n': break;
                        case '\r': if (index + 1 < source.Length && source[index + 1] == '\n') index++; break;
                        case '\\': case '\'': case '"': case '/': result.Append(value); break;
                        default: throw new InvalidDataException("Unsupported YouTube Posts string escape.");
                    }
                }
            }
            throw new InvalidDataException("Unterminated YouTube Posts string.");
        }

        private static JObject ExtractContext(string html)
        {
            foreach (Match match in Regex.Matches(html, @"ytcfg\.set\s*\(\s*(?=\{)",
                RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
            {
                JObject config = ReadObject(html, match.Index + match.Length);
                JObject client = config["INNERTUBE_CONTEXT"]?["client"] as JObject;
                if (client != null)
                    return MinimalContext(new JObject { ["client"] = client });
            }
            return null;
        }

        private static JObject MinimalContext(JObject context)
        {
            JObject client = context?["client"] as JObject;
            if (client == null || string.IsNullOrWhiteSpace((string)client["clientName"]) ||
                string.IsNullOrWhiteSpace((string)client["clientVersion"]))
                throw new InvalidDataException("Invalid YouTube Posts client context.");
            var minimal = new JObject();
            foreach (string field in new[] { "clientName", "clientVersion", "hl", "gl", "visitorData" })
            {
                JToken value = client[field];
                if (value == null)
                    continue;
                if (value.Type != JTokenType.String || ((string)value).Length > 8192)
                    throw new InvalidDataException("Invalid YouTube Posts client context.");
                minimal[field] = (string)value;
            }
            return new JObject { ["client"] = minimal };
        }

        private static JObject DecodeToken(string channelId, string token)
        {
            if (token.Length > MaximumTokenLength)
                throw new ArgumentException("Posts page token exceeds the size limit.", nameof(token));
            try
            {
                JObject envelope = JObject.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(token)));
                if (envelope["channelId"]?.Type != JTokenType.String || (string)envelope["channelId"] != channelId ||
                    envelope["continuation"]?.Type != JTokenType.String ||
                    string.IsNullOrWhiteSpace((string)envelope["continuation"]))
                    throw new InvalidDataException("Invalid Posts page token.");
                envelope["context"] = MinimalContext(envelope["context"] as JObject);
                return envelope;
            }
            catch (Exception exception) when (exception is JsonException || exception is FormatException || exception is InvalidDataException)
            {
                throw new ArgumentException("Posts page token is invalid or belongs to another channel.", nameof(token), exception);
            }
        }

        private static string EncodeToken(string channelId, string continuation, JObject context)
        {
            string token = Convert.ToBase64String(Encoding.UTF8.GetBytes(new JObject
            {
                ["channelId"] = channelId, ["continuation"] = continuation, ["context"] = context
            }.ToString(Formatting.None)));
            if (token.Length > MaximumTokenLength)
                throw new InvalidDataException("YouTube Posts continuation exceeded the size limit.");
            return token;
        }

        private static void ParseFeed(JToken node, List<ChannelPost> posts, HashSet<string> ids, ref string continuation)
        {
            if (node is JObject obj)
            {
                JToken post = obj["backstagePostRenderer"];
                if (post != null)
                {
                    string id = (string)post["postId"];
                    if (!string.IsNullOrWhiteSpace(id) && ids.Add(id))
                    {
                        JToken image = post["backstageAttachment"]?["backstageImageRenderer"]?["image"];
                        if (image == null)
                            image = post["backstageAttachment"]?["postMultiImageRenderer"]?["images"]?.FirstOrDefault()?["backstageImageRenderer"]?["image"];
                        posts.Add(new ChannelPost
                        {
                            Id = id, AuthorName = ReadText(post["authorText"]),
                            AuthorThumbnailUrl = ReadImage(post["authorThumbnail"]?["thumbnails"], 160),
                            Text = ReadText(post["contentText"]), PublishedText = ReadText(post["publishedTimeText"]),
                            LikeCountText = ReadText(post["voteCount"]), ImageUrl = ReadImage(image?["thumbnails"], 1280),
                            WebUrl = "https://www.youtube.com/post/" + Uri.EscapeDataString(id)
                        });
                    }
                    return;
                }
                string next = (string)obj["continuationItemRenderer"]?["continuationEndpoint"]?["continuationCommand"]?["token"];
                if (string.IsNullOrWhiteSpace(next))
                    next = (string)obj["nextContinuationData"]?["continuation"];
                if (!string.IsNullOrWhiteSpace(next))
                    continuation = next;
                foreach (JProperty property in obj.Properties())
                {
                    if (property.Name == "recommendations" || property.Name == "secondaryContents" ||
                        property.Name == "replies" || property.Name == "backstageCommentsRenderer")
                        continue;
                    ParseFeed(property.Value, posts, ids, ref continuation);
                }
            }
            else if (node is JArray array)
                foreach (JToken child in array)
                    ParseFeed(child, posts, ids, ref continuation);
        }

        private static string ReadText(JToken text)
        {
            if (text?["simpleText"]?.Type == JTokenType.String)
                return (string)text["simpleText"];
            JArray runs = text?["runs"] as JArray;
            return runs == null ? null : string.Concat(runs.Select(run => (string)run["text"]));
        }

        private static string ReadImage(JToken thumbnails, int preferredWidth)
        {
            if (!(thumbnails is JArray array))
                return null;
            string selected = null;
            int selectedWidth = 0;
            foreach (JToken thumbnail in array)
            {
                string url = (string)thumbnail["url"];
                if (url != null && url.StartsWith("//", StringComparison.Ordinal))
                    url = "https:" + url;
                Uri parsed;
                if (url == null || url.Length > 8192 || !Uri.TryCreate(url, UriKind.Absolute, out parsed) ||
                    (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
                    continue;
                int width;
                if (!int.TryParse((string)thumbnail["width"], out width) || width <= 0)
                    width = int.MaxValue;
                if (selected == null || width <= preferredWidth && (selectedWidth > preferredWidth || width > selectedWidth) ||
                    width > preferredWidth && selectedWidth > preferredWidth && width < selectedWidth)
                {
                    selected = parsed.AbsoluteUri;
                    selectedWidth = width;
                }
            }
            return selected;
        }
    }
}
