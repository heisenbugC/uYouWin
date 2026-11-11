using System.Collections.Generic;

namespace uYouWin.Models
{
    public sealed class ChannelPost
    {
        public string Id { get; set; }
        public string AuthorName { get; set; }
        public string AuthorThumbnailUrl { get; set; }
        public string Text { get; set; }
        public string PublishedText { get; set; }
        public string LikeCountText { get; set; }
        public string ImageUrl { get; set; }
        public string WebUrl { get; set; }
    }

    public sealed class ChannelPostPage
    {
        public List<ChannelPost> Posts { get; set; } = new List<ChannelPost>();
        public string NextPageToken { get; set; }
    }
}
