using System.Collections.Generic;

namespace uYouWin.Models
{
    public class VideoComment
    {
        public string Id { get; set; }

        public string Author { get; set; }

        public string Text { get; set; }

        public string PublishedText { get; set; }

        public string ThumbnailUrl { get; set; }
    }

    public sealed class VideoCommentPage
    {
        public List<VideoComment> Comments { get; set; } = new List<VideoComment>();

        public string NextPageToken { get; set; }
    }
}
