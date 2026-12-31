namespace LANReader.Server
{
    public class BookLibraryInformation
    {
        /// <summary>
        /// 记录最新收录的book id
        /// </summary>
        public int bookMaxId { get; set;}

        /// <summary>
        /// 书籍库中书籍列表
        /// </summary>
        public Dictionary<int, BookInformation> books { get; set;}

        /// <summary>
        /// 书籍的评论
        /// </summary>
        public Dictionary<int, BookComment> comments { get; set;}

        public int knowledgeMaxId { get; set; }
        public Dictionary<int, KnowledgeCategory> knowledgeCategories { get; set; } = new();
    }

    public class BookComment
    {
        public List<string> bookComments { get; set;}
        public Dictionary<int, PageComment> pageComments { get; set;}

        public class PageComment
        {
            /// <summary>
            /// 对应页面. 从1开始.
            /// </summary>
            public int page { get; set;}
            public List<PageComment.Comment> comments { get; set;}

            public class Comment
            {
                /// <summary>
                /// 页面的第几个评论
                /// </summary>
                public int id { get; set;}
                public string comment { get; set;}
            }
        }
    }

    public class KnowledgeCategory
    {
        public int id { get; set; }
        public string name { get; set; } = string.Empty;
        public string description { get; set; } = string.Empty;
        public int itemMaxId { get; set; }
        public List<KnowledgeItem> items { get; set; } = new();
    }

    public class KnowledgeItem
    {
        public int id { get; set; }
        /// <summary>"book" 或 "link"</summary>
        public string type { get; set; } = "book";
        public int? bookId { get; set; }
        public string title { get; set; } = string.Empty;
        public string url { get; set; } = string.Empty;
        public string note { get; set; } = string.Empty;
        public int commentMaxId { get; set; }
        public List<KnowledgeComment> comments { get; set; } = new();
    }

    public class KnowledgeComment
    {
        public int id { get; set; }
        public string content { get; set; } = string.Empty;
        public DateTime createdAt { get; set; } = DateTime.Now;
    }
}