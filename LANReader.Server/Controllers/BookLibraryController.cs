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
        public IEnumerable<BookInfo> GetBooks()
        {
            var source = service.GetBooks();
            var result = new List<BookInfo>();
            foreach(var book in source)
            {
                var bookInfo = new BookInfo();
                bookInfo.id = book.id;
                bookInfo.name = book.name;
                bookInfo.lastReadTime = book.lastReadTime;
                bookInfo.description = service.GetComments(book.id, 1)?.comments?[0]?.comment;

                result.Add(bookInfo);
            }
            return result;
        }

        public class BookInfo
        {
            public int id { get; set; }
            public string name { get; set; }
            public DateOnly lastReadTime { get; set; }
            public string description { get; set; }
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
