using System.Security.Cryptography;
using MakerLedger.Api.Auth;
using MakerLedger.Api.Shops;
using MakerLedger.Infrastructure.Importing;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MakerLedger.Api.Live;

namespace MakerLedger.Api.Importing;

public sealed record ImportBatchDto(
    int Id,
    string Source,
    string? FileName,
    DateTimeOffset ImportedAt,
    int RowsRead,
    int OrdersAdded,
    int OrdersSkippedAsDuplicates,
    int ItemsAdded,
    int UnmatchedItems,
    int ProblemCount);

[ApiController]
[Authorize]
[Route("api/shops/{shopId:int}/imports")]
[LiveUpdates(LiveArea.Orders)]
public sealed class ImportsController(MakerLedgerDbContext db, OrderImporter importer) : ControllerBase
{
    /// <summary>5 MB is about 20,000 order rows, far more than a year of sales for a small shop.</summary>
    public const long MaxFileBytes = 5 * 1024 * 1024;

    /// <summary>
    /// Upload an Etsy "Order Items" CSV. Safe to upload the same or overlapping files again:
    /// orders already in the shop are skipped and counted, never duplicated.
    /// </summary>
    [HttpPost]
    [RequestSizeLimit(MaxFileBytes + 64 * 1024)] // + room for the multipart envelope
    [ProducesResponseType<ImportReport>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ImportReport>> Upload(int shopId, IFormFile? file, CancellationToken ct)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        if (file is null || file.Length == 0)
        {
            return ValidationProblem(new ValidationProblemDetails { Title = "No file", Detail = "Choose an Etsy CSV file to upload (form field 'file')." });
        }

        if (file.Length > MaxFileBytes)
        {
            return ValidationProblem(new ValidationProblemDetails { Title = "File too large", Detail = "The file is over 5 MB. Export a shorter date range from Etsy." });
        }

        if (!Path.GetExtension(file.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return ValidationProblem(new ValidationProblemDetails { Title = "Not a CSV", Detail = "Upload the .csv file Etsy gives you (Download Data > Orders > Order Items)." });
        }

        // Copy to memory once: we read it twice (fingerprint, then parse), and it's at most 5 MB.
        await using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        buffer.Position = 0;
        var sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(buffer, ct));
        buffer.Position = 0;

        try
        {
            var report = await importer.ImportAsync(shopId, new EtsyCsvOrderSource(buffer), Path.GetFileName(file.FileName), sha256, ct);
            return report;
        }
        catch (ConcurrentImportException ex)
        {
            return Problem(title: "Import collided with another import", detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }

    /// <summary>Import history for the shop, newest first.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ImportBatchDto>>> History(int shopId, CancellationToken ct)
    {
        if (!await db.UserOwnsShopAsync(User.GetUserId(), shopId, ct)) return NotFound();

        return await db.ImportBatches
            .Where(b => b.ShopId == shopId)
            .OrderByDescending(b => b.ImportedAt)
            .Select(b => new ImportBatchDto(b.Id, b.Source, b.FileName, b.ImportedAt, b.RowsRead, b.OrdersAdded,
                b.OrdersSkippedAsDuplicates, b.ItemsAdded, b.UnmatchedItems, b.ProblemCount))
            .ToListAsync(ct);
    }
}
