using ApplePDF.PdfKit;
using System.Text.Json;

namespace LANReader.Server.Services
{
    public class BookLibraryService
    {
        private static string BookLibraryFilePath = @"LANReader.data.json"; //数据库路径

        // 定时存储
        private System.Threading.Timer _timer;
        private bool needUpdateJson = false;

        /// <summary>
        /// 与存储的json书籍库对应的数据
        /// </summary>
        private BookLibraryInformation bookLibrary { get; }

        /// <summary>
        /// 加载Pdf文件缓存的对象，避免请求同一文件时多次加载
        /// </summary>
        private Dictionary<int, PdfDocument> docCache { get; } = new();
        private Dictionary<int, List<OutlineInformation>> outlineCache { get; } = new();
        public BookLibraryService()
        {
            if (System.IO.File.Exists(BookLibraryFilePath))
            {
                var bookJson = System.IO.File.ReadAllText(BookLibraryFilePath);
                bookLibrary = JsonSerializer.Deserialize<BookLibraryInformation>(bookJson);
            }

            bookLibrary ??= new();
            bookLibrary.books ??= new();
            bookLibrary.comments ??= new();

            _timer = new(
                async _ => await SaveProgress(),
                null,
                TimeSpan.FromSeconds(30),
                TimeSpan.FromSeconds(30)
            );
        }

        private async Task SaveProgress()
        {
            if (needUpdateJson)
            {
                var bookLibrary = JsonSerializer.Serialize(this.bookLibrary, new JsonSerializerOptions()
                {
                    WriteIndented = true,          // 相当于 JavaScript 中的格式化
                    IndentCharacter = ' ',         // 使用空格缩进 (默认)
                    IndentSize = 2,                 // 2个空格缩进
                });
                await System.IO.File.WriteAllTextAsync(BookLibraryFilePath, bookLibrary);
                needUpdateJson = false;
            }
        }

        public IEnumerable<BookInformation> GetBooks()
        {
            return bookLibrary.books.Values;
        }

        public BookInformation GetBook(int id)
        {
            bookLibrary.books.TryGetValue(id, out var book);
            return book;
        }

        public BookInformation AddBook(string filePath)
        {
            if(filePath.StartsWith('"'))
            {
                filePath = filePath.Split('"')[1];
            }

            if (File.Exists(filePath) && !bookLibrary.books.Values.Any((b) => b.filePath == filePath))
            {
                var newBook = new BookInformation()
                {
                    id = bookLibrary.bookMaxId + 1,
                    name = Path.GetFileNameWithoutExtension(filePath),
                    filePath = filePath,
                    lastReadTime = DateOnly.FromDateTime(DateTime.Now)
                };
                bookLibrary.books.Add(newBook.id, newBook);
                bookLibrary.bookMaxId = newBook.id;
                
                this.MarkNeedUpdateLibrary();
                return newBook;
            }

            return null;
        }

        public PdfDocument GetDocument(BookInformation book)
        {
            if (docCache.TryGetValue(book.id, out var document))
            {
                return document;
            }

            document = ApplePDF.PdfKit.Pdfium.Instance.LoadPdfDocument(book.filePath, string.Empty);
            docCache[book.id] = document;
            return document;
        }

        public void MarkNeedUpdateLibrary()
        {
            needUpdateJson = true;
        }

        internal byte[] GetPageImage(int id, int pageNumber)
        {
            var book = this.GetBook(id);
            var document = this.GetDocument(book);

            //更新书籍阅读的信息
            book.lastPageNumber = pageNumber;
            book.lastReadTime = DateOnly.FromDateTime(DateTime.Now);
            this.MarkNeedUpdateLibrary();

            var page = document.GetPage(pageNumber - 1);// Pdfium从0开始索引页面

            var pageSize = page.GetSize();

            var flags = (int)(PDFiumCore.RenderFlags.OptimizeTextForLcd | PDFiumCore.RenderFlags.RenderAnnotations | PDFiumCore.RenderFlags.RenderForPrinting);
            var scale = 2000f / pageSize.Width;
            var imageBGRABytes = page.Draw(scale, scale, flags);

            byte[] convertBGRAtoRGBAInPlace(byte[] pixels)
            {
                if (pixels.Length % 4 != 0)
                    throw new ArgumentException("Input length must be a multiple of 4.");

                for (int i = 0; i < pixels.Length; i += 4)
                {
                    (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
                }

                return pixels;
            }

            var imageRGBA = convertBGRAtoRGBAInPlace(imageBGRABytes);

            var ms = new MemoryStream();
            new StbImageWriteSharp.ImageWriter().WritePng(imageRGBA, (int)(pageSize.Width * scale), (int)(pageSize.Height * scale), StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, ms);

            return ms.ToArray();
        }

        /// <summary>
        /// 对该页面内容添加评论
        /// </summary>
        /// <param name="bookId"/>
        /// <param name="pageId"/>
        /// <param name="text"></param>
        internal void AddComment(int bookId, int pageId, string text)
        {
            if(bookLibrary.comments.TryGetValue(bookId, out var bookComment))
            {
            }
            else
            {
                bookComment = new();
                bookLibrary.comments.Add(bookId, bookComment);
            }
            bookComment.pageComments ??= new();

            if(bookComment.pageComments.TryGetValue(pageId, out var pageComment))
            {
            }
            else
            {
                pageComment = new();
                 bookComment.pageComments.Add(pageId, pageComment);
            }

            pageComment.comments ??= new();
            pageComment.comments.Add(text);

            this.MarkNeedUpdateLibrary();
        }

        internal List<OutlineInformation> GetOutlines(int id)
        {
            if(outlineCache.TryGetValue(id, out var bookmarks))
            {
                return bookmarks;
            }

            var book = this.GetBook(id);
            var document = this.GetDocument(book);
            var rootBookmark = document.OutlineRoot;
            if (rootBookmark != null)
            {
                bookmarks = new List<OutlineInformation>();
                if(rootBookmark.ChildrenCount > 0)
                {
                    //添加一级书签
                    foreach (var child in rootBookmark.Children)
                    {
                        var firstLevelBookmark = new OutlineInformation() { page = child.Destination.PageIndex + 1, text = child.Label };
                        bookmarks.Add(firstLevelBookmark);

                        //添加二级书签
                        if(child.ChildrenCount > 0)
                        {
                            firstLevelBookmark.children = new();
                        
                            foreach (var child2 in child.Children)
                            {
                                var secondLevelBookmark = new OutlineInformation() { page = child2.Destination.PageIndex + 1, text = child2.Label };
                                firstLevelBookmark.children.Add(secondLevelBookmark);

                                //添加三级书签
                                if(child2.ChildrenCount > 0)
                                {
                                    secondLevelBookmark.children = new();
                                    foreach (var child3 in child2.Children)
                                    {
                                        var thirdLevelBookmark = new OutlineInformation() { page = child3.Destination.PageIndex + 1, text = child3.Label };
                                        secondLevelBookmark.children.Add(thirdLevelBookmark);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            outlineCache[id] = bookmarks;
            return bookmarks;
        }

        internal List<string> GetComments(int id, int pageNumber)
        {
            return bookLibrary.comments?[id].pageComments?[pageNumber].comments;
        }
    }
}