// TRAINING SAMPLE: deliberately vulnerable. Not compiled into the app. See README.md.
using Microsoft.AspNetCore.Mvc;

namespace Samples.Vulnerable;

[ApiController]
[Route("notices")]
public sealed class NoticeController : Controller
{
    // TRUE POSITIVE (CWE-79): the search term is written into HTML without encoding.
    // /notices/search?q=<script>alert(document.cookie)</script> runs script in the victim's session.
    [HttpGet("search")]
    public ContentResult Search(string q)
    {
        var html = "<html><body><h1>Results for " + q + "</h1></body></html>";
        return Content(html, "text/html");
    }
}
