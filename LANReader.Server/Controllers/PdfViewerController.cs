using LANReader.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace LANReader.Server.Controllers
{
    [Route("api/book/")]
    [ApiController]
    public class PdfViewerController : ControllerBase
    {
        private BookLibraryService service;

        public PdfViewerController(BookLibraryService service)
        {
            this.service = service;
        }

        [HttpGet("{id:int}")]
        public IActionResult GetBook(int id)
        {
            var book = service.GetBook(id);

            if (book == null)
                return NotFound();

            return Ok(book.name);
        }

        [HttpGet("{id:int}/page/{pageNumber:int}")]
        public IActionResult GetPageImage(int id, int pageNumber)
        {
            var page = service.GetPageImage(id, pageNumber);

            return File(page, "image/png");
        }

        [HttpGet("{id:int}/count")]
        public IActionResult GetPageCount(int id)
        {
            var book = service.GetBook(id);
            var document = service.GetDocument(book);
            return Ok(document.PageCount);
        }

         [HttpGet("{id:int}/last")]
        public IActionResult GetLastPage(int id)
        {
            var book = service.GetBook(id);
            return Ok(book.lastPageNumber);
        }

        [HttpPost("{id:int}/page/{pageNumber:int}/addComment/{commentId:int}")]
        public IActionResult AddComment(int id, int pageNumber, int commentId, [FromBody] AddCommentRequest req)
        {
            service.AddComment(id, pageNumber, commentId, req.comment);

            return Ok(1);
        }

        public class AddCommentRequest
        {
            public string comment { get; set; } = "";
        }

        public class OutlineItem
        {
            public int page {get; set;}
            public string title {get; set;}
        }

        [HttpGet("{id:int}/outlines")]
        public IEnumerable<OutlineItem> GetOutlines(int id)
        {
            var bookOutlines = service.GetOutlines(id);
            var outlineItems = new List<OutlineItem>();
            foreach(var outline1 in bookOutlines)
            {
                outlineItems.Add(new(){ page = outline1.page, title = outline1.text});
                if(outline1.children != null)
                {
                    foreach(var outline2 in outline1.children)
                    {
                        outlineItems.Add(new(){ page = outline2.page, title = "--" + outline2.text});
                        if(outline2.children != null)
                        {
                            foreach(var outline3 in outline2.children)
                            {
                                outlineItems.Add(new(){ page = outline3.page, title = "----" + outline3.text});
                                if(outline3.children != null)
                                {
                                    foreach(var outline4 in outline3.children)
                                    {
                                        outlineItems.Add(new(){ page = outline4.page, title = "------" + outline4.text});
                                        if(outline4.children != null)
                                        {
                                            foreach(var outline5 in outline4.children)
                                            {
                                                outlineItems.Add(new(){ page = outline5.page, title = "--------" + outline5.text});
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }

            return outlineItems;
        }

        public class CommentItem
        {
            public int page { get; set; }
            public int id { get; set; }
            public string comment { get; set; }
        }

        [HttpGet("{id:int}/page/{pageNumber:int}/comments")]
        public async Task<ActionResult<IEnumerable<CommentItem>>> GetComments(int id, int pageNumber, 
            [FromQuery] int mode = 0, //-1 is load top, 0 is load current page, 1 is load bottom
            [FromQuery] int top = 0,
            [FromQuery] int bottom = 0)
        {
            var bookComments = service.GetComments(id);

            if(bookComments == null) return Ok(new());

            //只显示当前页的评论
            if(top == 0 && bottom == 0 && mode == 0)
            {
                if(bookComments.pageComments.ContainsKey(pageNumber))
                {
                    return Ok(bookComments.pageComments[pageNumber].comments.Select(p => new
                    {
                        page = pageNumber,
                        id = p.id,
                        comment = p.comment
                    }));
                }
            }

            var targetPage = new List<BookComment.PageComment>();
            //排序
            var sortedPage = bookComments.pageComments
                .OrderBy(x => x.Key)
                .Select(x => x.Value)
                .ToList();
            if(mode == -1)
            {
                targetPage.AddRange(sortedPage
                    .Where(x =>
                     (top != 0 && x.page < top) ||
                     (top == 0 && x.page < pageNumber)) //还未加载列表时
                    .TakeLast(3));  // 取最靠近 top 的三个
                targetPage.AddRange(sortedPage
                    .Where(x => x.page >= top && x.page <= bottom));
            }

            if(mode == 1)
            {
                targetPage.AddRange(sortedPage
                    .Where(x => x.page >= top && x.page <= bottom));
                targetPage.AddRange(sortedPage
                    .Where(x => 
                    (bottom != 0 && x.page > bottom) ||
                    (bottom == 0 && x.page > pageNumber))
                    .Take(3));  // 取最靠近 bottom 的三个
            }

            var targetComments = new List<CommentItem>();
            foreach(var p in targetPage)
            {
                foreach(var c in p.comments)
                {
                    targetComments.Add(new()
                    {
                        page = p.page,
                        id = c.id,
                        comment = c.comment
                    });
                }
            }
            
            return Ok(targetComments);
        }

        [HttpGet("{id:int}/page/{pageNumber:int}/comments/hasMoreBefore")]
        public async Task<ActionResult<bool>> hasMoreBefore(int id, int pageNumber)
        {
            var result = service.GetComments(id)?.pageComments?.Any(x => x.Key < pageNumber);
            return Ok(result ?? false);
        }

        [HttpGet("{id:int}/page/{pageNumber:int}/comments/hasMoreAfter")]
        public async Task<ActionResult<bool>> hasMoreAfter(int id, int pageNumber)
        {
            var result = service.GetComments(id)?.pageComments?.Any(x => x.Key > pageNumber);
            return Ok(result ?? false);
        }

        [HttpGet("{id:int}/page/{pageNumber:int}/enabledDark")]
        public IActionResult GetEnabledDark(int id, int pageNumber)
        {
             return Ok(service.EnabledDark ? 1 : 0);
        }

        [HttpPost("{id:int}/page/{pageNumber:int}/enabledDark")]
        public IActionResult UpdateDarkMode(int id, int pageNumber, [FromBody] EnabledDarkRequest req)
        {
            service.EnabledDark = req.enabledDark;
            return Ok(1);
        }

        public class EnabledDarkRequest
        {
            public bool enabledDark { get; set; } = false;
        }

        [HttpGet("{id:int}/page/{pageNumber:int}/text")]
        public async Task<ActionResult<string>> GetPageText(int id, int pageNumber)
        {
            var text = await service.GetPageTextAsync(id, pageNumber);

            return Ok(text);
        }
    }
}