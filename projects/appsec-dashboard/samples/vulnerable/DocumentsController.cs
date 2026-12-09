// TRAINING SAMPLE: deliberately vulnerable. Not compiled into the app. See README.md.
using Microsoft.AspNetCore.Mvc;

namespace Samples.Vulnerable;

[ApiController]
[Route("api/documents")]
public sealed class DocumentsController(IDocumentStore store) : ControllerBase
{
    // TRUE POSITIVE (CWE-862 / CWE-639): no [Authorize] and no ownership check.
    // Any caller can walk ids 1, 2, 3... and download every applicant's documents (IDOR).
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var doc = await store.FindAsync(id);
        return doc is null ? NotFound() : File(doc.Content, doc.ContentType, doc.FileName);
    }
}

public interface IDocumentStore
{
    Task<StoredDocument?> FindAsync(int id);
}

public sealed record StoredDocument(byte[] Content, string ContentType, string FileName, string OwnerId);
