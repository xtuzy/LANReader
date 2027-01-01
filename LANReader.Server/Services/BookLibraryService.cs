using ApplePDF.PdfKit;
using Linguamark.Models;
using Linguamark.Services;
using System.Text.Json;

namespace LANReader.Server.Services
{
    public class BookLibraryService
    {
        private static string BookLibraryFilePath = null; //数据库路径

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
        public bool EnabledDark = false;
        public BookLibraryService()
        {
            BookLibraryFilePath = @"LANReader.data.json";

            string GetShortcutTarget(string shortcutPath)
            {
                try
                {
                    Vanara.Windows.Shell.ShellLink lnk = new(shortcutPath);
                    
                    return lnk.TargetPath;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"读取失败: {ex.Message}");
                    return string.Empty;
                }
            }

            var linkFullPath = Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, BookLibraryFilePath + ".lnk");
            if(System.IO.File.Exists(linkFullPath))
            {
                BookLibraryFilePath = GetShortcutTarget(linkFullPath);
                var bookJson = System.IO.File.ReadAllText(BookLibraryFilePath);
                bookLibrary = JsonSerializer.Deserialize<BookLibraryInformation>(bookJson);
            }
            else if (System.IO.File.Exists(BookLibraryFilePath))
            {
                var bookJson = System.IO.File.ReadAllText(BookLibraryFilePath);
                bookLibrary = JsonSerializer.Deserialize<BookLibraryInformation>(bookJson);
            }

            bookLibrary ??= new();
            bookLibrary.books ??= new();
            bookLibrary.comments ??= new();
            bookLibrary.knowledgeCategories ??= new();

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
                    //lastReadTime = DateOnly.FromDateTime(DateTime.Now),
                    lastReadDateTime = DateTime.Now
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

            using var page = document.GetPage(pageNumber - 1);// Pdfium从0开始索引页面

            var pageSize = page.GetSize();

            var flags = (int)( PDFiumCore.RenderFlags.RenderAnnotations | PDFiumCore.RenderFlags.RenderForPrinting);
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

            byte[] convertBGRAtoRGBAAndDarkMode(byte[] pixels)
            {
                //透明部分交给浏览器的深色模式
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    byte b = pixels[i];
                    byte g = pixels[i + 1];
                    byte r = pixels[i + 2];
                    byte a = pixels[i + 3];
                    
                    if(b == 0 && g == 0 && r == 0 && a== 0)
                    {
                        continue;
                    }

                    // 1. 还原预乘（关键）
                    if (a != 255 && a != 0)
                    {
                        r = (byte)(r * 255 / a);
                        g = (byte)(g * 255 / a);
                        b = (byte)(b * 255 / a);
                    }

                    // 2. 亮度
                    int l = (r * 299 + g * 587 + b * 114) / 1000;

                    byte v;

                    if (l > 220)
                    {
                        // 纸张
                        v = 18;
                    }
                    else if (l < 90)
                    {
                        // 文字（变亮）
                        v = 240;
                    }
                    else
                    {
                        // 边缘抗锯齿
                        v = (byte)(255 - l * 0.7);
                    }

                    pixels[i] = v;
                    pixels[i + 1] = v;
                    pixels[i + 2] = v;
                    pixels[i + 3] = 255;
                }

                return pixels;
            }

            var imageRGBA = this.EnabledDark ? convertBGRAtoRGBAAndDarkMode(imageBGRABytes) : convertBGRAtoRGBAInPlace(imageBGRABytes);

            var ms = new MemoryStream();
            new StbImageWriteSharp.ImageWriter().WritePng(imageRGBA, (int)(pageSize.Width * scale), (int)(pageSize.Height * scale), StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, ms);

            var result = ms.ToArray();
            return result;
        }

        /// <summary>
        /// 对该页面内容添加评论
        /// </summary>
        /// <param name="bookId"/>
        /// <param name="pageId"/>
        /// <param name="text"></param>
        internal void AddComment(int bookId, int pageId, int commentId, string text)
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
                pageComment = new(){ page =  pageId };
                bookComment.pageComments.Add(pageId, pageComment);
            }

            pageComment.comments ??= new();
            var targetComment = pageComment.comments.Find((c) => c.id == commentId);
            //更新旧comment
            if(targetComment != null)
            {
                targetComment.comment = text;
            }
            //添加新的comment
            else
            {
                pageComment.comments.Add(new(){ id = pageComment.comments.Count + 1, comment = text });
            }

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
                    OutlineInformation GetOutline(PdfOutline pdfOutline)
                    {
                        var outline =  new OutlineInformation() { page = pdfOutline.Destination.PageIndex + 1, text = pdfOutline.Label };

                        //添加子级书签
                        if(pdfOutline.ChildrenCount > 0)
                        {
                            outline.children = new();
                        
                            foreach (var child2 in pdfOutline.Children)
                            {
                                var childOutline = GetOutline(child2);
                                outline.children.Add(childOutline);
                            }
                        }

                        return outline;
                    }

                    //添加一级书签
                    foreach (var child in rootBookmark.Children)
                    {
                        var firstLevelBookmark = GetOutline(child);
                        bookmarks.Add(firstLevelBookmark);
                    }
                }
            }

            outlineCache[id] = bookmarks;
            return bookmarks;
        }

        internal BookComment.PageComment GetComments(int bookId, int pageNumber)
        {
            if(bookLibrary.comments?.ContainsKey(bookId) == true)
            {
                if(bookLibrary.comments?[bookId].pageComments?.ContainsKey(pageNumber) == true)
                {
                    return bookLibrary.comments?[bookId].pageComments?[pageNumber];
                }
            }

            return null;
        }

        internal BookComment GetComments(int bookId)
        {
            if(bookLibrary.comments?.ContainsKey(bookId) == true)
            {
                return bookLibrary.comments?[bookId];
            }

            return null;
        }

        internal async Task<string> GetPageTextAsync(int bookId, int pageNumber)
        {
            var book = this.GetBook(bookId);
            var document = this.GetDocument(book);

            //更新书籍阅读的信息
            book.lastPageNumber = pageNumber;
            book.lastReadTime = DateOnly.FromDateTime(DateTime.Now);
            this.MarkNeedUpdateLibrary();

            using var page = document.GetPage(pageNumber - 1);// Pdfium从0开始索引页面

            var text = page.Text;

            var options = new AnalyzerOptions()
            {
                Level = VocabLevel.Beginner,
            };
            string resolvedDict = FindDefaultDictPath();
            var dict = new GradedDictionary();
            dict.LoadFromFile(resolvedDict);
            FreeTranslator? translator = options.EnableOnlineFallback
                ? new FreeTranslator(options.TranslateBaseUrl, options.TargetLang, options.UseTranslationCache)
                : null;

            var analyzer = new ArticleAnalyzer(dict, translator);
            var result = await analyzer.AnalyzeAsync(text, options);
            return result?.AnnotatedText;
        }

        static string FindDefaultDictPath()
        {
            string baseDir = AppContext.BaseDirectory;
            string[] candidates =
            [
                Path.Combine(baseDir, "dicts", "graded-vocab.json"),
        Path.Combine(baseDir, "dicts", "graded-vocab-hot.json"),
        Path.Combine(Directory.GetCurrentDirectory(), "dicts", "graded-vocab.json"),
        Path.Combine(Directory.GetCurrentDirectory(), "dicts", "graded-vocab-hot.json")
            ];
            return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
        }

        public IEnumerable<KnowledgeCategory> GetKnowledgeCategories()
        {
            return bookLibrary.knowledgeCategories.Values.OrderBy(c => c.id);
        }

        public KnowledgeCategory? GetKnowledgeCategory(int id)
        {
            bookLibrary.knowledgeCategories.TryGetValue(id, out var category);
            return category;
        }

        public KnowledgeCategory AddKnowledgeCategory(string name, string description)
        {
            var category = new KnowledgeCategory
            {
                id = ++bookLibrary.knowledgeMaxId,
                name = name.Trim(),
                description = description.Trim()
            };
            bookLibrary.knowledgeCategories[category.id] = category;
            MarkNeedUpdateLibrary();
            return category;
        }

        public void UpdateKnowledgeCategory(int id, string name, string description)
        {
            if (bookLibrary.knowledgeCategories.TryGetValue(id, out var category))
            {
                category.name = name.Trim();
                category.description = description.Trim();
                MarkNeedUpdateLibrary();
            }
        }

        public void DeleteKnowledgeCategory(int id)
        {
            if (bookLibrary.knowledgeCategories.Remove(id))
            {
                MarkNeedUpdateLibrary();
            }
        }

        public void AddKnowledgeBookItem(int categoryId, int bookId, string note)
        {
            if (!bookLibrary.knowledgeCategories.TryGetValue(categoryId, out var category))
                return;

            var book = GetBook(bookId);
            if (book == null)
                return;

            category.items.Add(new KnowledgeItem
            {
                id = ++category.itemMaxId,
                type = "book",
                bookId = bookId,
                title = book.name,
                note = note.Trim()
            });
            MarkNeedUpdateLibrary();
        }

        public void AddKnowledgeLinkItem(int categoryId, string title, string url, string note)
        {
            if (!bookLibrary.knowledgeCategories.TryGetValue(categoryId, out var category))
                return;

            var trimmedUrl = url.Trim();
            if (!trimmedUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !trimmedUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                trimmedUrl = "https://" + trimmedUrl;
            }

            category.items.Add(new KnowledgeItem
            {
                id = ++category.itemMaxId,
                type = "link",
                title = string.IsNullOrWhiteSpace(title) ? trimmedUrl : title.Trim(),
                url = trimmedUrl,
                note = note.Trim()
            });
            MarkNeedUpdateLibrary();
        }

        public void UpdateKnowledgeItem(int categoryId, int itemId, string title, string url, string note)
        {
            if (!bookLibrary.knowledgeCategories.TryGetValue(categoryId, out var category))
                return;

            var item = category.items.FirstOrDefault(i => i.id == itemId);
            if (item == null)
                return;

            if (item.type == "link")
            {
                item.title = title.Trim();
                var trimmedUrl = url.Trim();
                if (!trimmedUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !trimmedUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    trimmedUrl = "https://" + trimmedUrl;
                }
                item.url = trimmedUrl;
            }

            item.note = note.Trim();
            MarkNeedUpdateLibrary();
        }

        public void DeleteKnowledgeItem(int categoryId, int itemId)
        {
            if (!bookLibrary.knowledgeCategories.TryGetValue(categoryId, out var category))
                return;

            if (category.items.RemoveAll(i => i.id == itemId) > 0)
            {
                MarkNeedUpdateLibrary();
            }
        }

        public KnowledgeItem? GetKnowledgeItem(int categoryId, int itemId)
        {
            var category = GetKnowledgeCategory(categoryId);
            return category?.items.FirstOrDefault(i => i.id == itemId);
        }

        public void AddKnowledgeItemComment(int categoryId, int itemId, string content)
        {
            var item = GetKnowledgeItem(categoryId, itemId);
            if (item == null || string.IsNullOrWhiteSpace(content))
                return;

            item.comments ??= new();
            item.comments.Add(new KnowledgeComment
            {
                id = ++item.commentMaxId,
                content = content.Trim(),
                createdAt = DateTime.Now
            });
            MarkNeedUpdateLibrary();
        }

        public void UpdateKnowledgeItemComment(int categoryId, int itemId, int commentId, string content)
        {
            var item = GetKnowledgeItem(categoryId, itemId);
            var comment = item?.comments?.FirstOrDefault(c => c.id == commentId);
            if (comment == null || string.IsNullOrWhiteSpace(content))
                return;

            comment.content = content.Trim();
            MarkNeedUpdateLibrary();
        }

        public void DeleteKnowledgeItemComment(int categoryId, int itemId, int commentId)
        {
            var item = GetKnowledgeItem(categoryId, itemId);
            if (item?.comments != null && item.comments.RemoveAll(c => c.id == commentId) > 0)
            {
                MarkNeedUpdateLibrary();
            }
        }

        // 在 BookLibraryService 类中新增：
        public void TouchBookReadTime(int bookId)
        {
            if (bookLibrary.books.TryGetValue(bookId, out var book))
            {
                var now = DateTime.Now;
                book.lastReadTime = DateOnly.FromDateTime(now);
                book.lastReadDateTime = now;
                MarkNeedUpdateLibrary();
            }
        }

        public IEnumerable<BookInformation> GetRecentBooks(int count = 3)
        {
            return bookLibrary.books.Values
                .OrderByDescending(b => b.lastReadDateTime ?? b.lastReadTime.ToDateTime(TimeOnly.MinValue))
                .Take(count);
        }
    }
}