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
            public int page { get; set;}
            public List<string> comments { get; set;}
        }
    }
}