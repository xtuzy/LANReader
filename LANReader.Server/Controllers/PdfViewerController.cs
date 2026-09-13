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

        [HttpPost("{id:int}/page/{pageNumber:int}/addComment")]
        public IActionResult AddComment(int id, int pageNumber, [FromBody] AddCommentRequest req)
        {
            service.AddComment(id, pageNumber, req.comment);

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
                            }
                        }
                    }
                }
            }

            return outlineItems;
        }

        [HttpGet("{id:int}/page/{pageNumber:int}/comments")]
        public IEnumerable<string> GetComments(int id, int pageNumber)
        {
            return service.GetComments(id, pageNumber);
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
    }
}