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
    }
}