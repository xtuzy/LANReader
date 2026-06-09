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
        private List<BookInformation> booklist { get; }

        /// <summary>
        /// 加载Pdf文件缓存的对象，避免请求同一文件时多次加载
        /// </summary>
        private Dictionary<int, PdfDocument> docCache { get; } = new();

        public BookLibraryService()
        {
            if (System.IO.File.Exists(BookLibraryFilePath))
            {
                var bookJson = System.IO.File.ReadAllText(BookLibraryFilePath);
                booklist = JsonSerializer.Deserialize<List<BookInformation>>(bookJson);
            }

            booklist ??= new();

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
                var books = JsonSerializer.Serialize(booklist, new JsonSerializerOptions()
                {
                    WriteIndented = true,          // 相当于 JavaScript 中的格式化
                    IndentCharacter = ' ',         // 使用空格缩进 (默认)
                    IndentSize = 2,                 // 2个空格缩进
                });
                await System.IO.File.WriteAllTextAsync(BookLibraryFilePath, books);
                needUpdateJson = false;
            }
        }

        public List<BookInformation> GetBooks()
        {
            return booklist;
        }

        public BookInformation GetBook(int id)
        {
            return booklist.First(x => x.id == id);
        }

        public BookInformation AddBook(string filePath)
        {
            if(filePath.StartsWith('"'))
            {
                filePath = filePath.Split('"')[1];
            }

            if (File.Exists(filePath) && !booklist.Any((b) => b.filePath == filePath))
            {
                var newBook = new BookInformation()
                {
                    id = booklist.Count > 0 ? booklist.Last().id + 1 : 0,
                    name = Path.GetFileNameWithoutExtension(filePath),
                    filePath = filePath,
                    lastReadTime = DateOnly.FromDateTime(DateTime.Now)
                };
                booklist.Add(newBook);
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

            var page = document.GetPage(pageNumber - 1);//从0开始索引页面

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
    }
}