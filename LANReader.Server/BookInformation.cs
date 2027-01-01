namespace LANReader.Server
{
    public class BookInformation
    {
        /// <summary>
        /// 书籍在书库库的唯一id
        /// </summary>
        public int id { get; set; }

        /// <summary>
        /// 书名
        /// </summary>
        public string name { get; set; }

        /// <summary>
        /// 文件在电脑上路径
        /// </summary>
        public string filePath { get; set; }

        /// <summary>
        /// 上次阅读到的页面. 从1开始.
        /// </summary>
        public int lastPageNumber { get; set; }

        /// <summary>
        /// 上次阅读日期
        /// </summary>
        public DateOnly lastReadTime { get; set; }

        /// <summary>
        /// 上次阅读时间（精确到分/秒，兼容旧的 lastReadTime）
        /// </summary>
        public DateTime? lastReadDateTime { get; set; }
    }


    public class OutlineInformation
    {
        /// <summary>
        /// outline指向的页面，从1开始.
        /// </summary>
        public int page;
        public string text;
        public List<OutlineInformation> children;
    }
}