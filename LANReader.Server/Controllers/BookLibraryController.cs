using LANReader.Server;
using LANReader.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace LANReader.Server.Controllers
{
    [Route("api/books")]
    [ApiController]
    public class BookLibraryController : ControllerBase
    {
        private BookLibraryService service;

        public BookLibraryController(BookLibraryService service)
        {
            this.service = service;
        }

        [HttpGet]
        public IEnumerable<BookInformation> GetBooks()
        {
            return service.GetBooks();
        }

        [HttpPost("add")]
        public IActionResult AddBook([FromBody] AddBookRequest req)
        {
            var book = service.AddBook(req.filePath);

            return Ok(book);
        }

        public class AddBookRequest
        {
            public string filePath { get; set; } = "";
        }
    }
}
