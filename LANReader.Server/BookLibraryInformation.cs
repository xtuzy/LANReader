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
}