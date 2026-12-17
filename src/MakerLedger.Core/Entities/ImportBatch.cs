namespace MakerLedger.Core.Entities;

/// <summary>A record of one import (one uploaded file, or one API sync): what came in and what was skipped.</summary>
public class ImportBatch
{
    public int Id { get; set; }

    public int ShopId { get; set; }
    public Shop? Shop { get; set; }

    /// <summary>"Etsy CSV" today; "Etsy API" later.</summary>
    public required string Source { get; set; }

    public string? FileName { get; set; }

    /// <summary>SHA-256 fingerprint of the file, to spot "you already imported this exact file".</summary>
    public string? FileSha256 { get; set; }

    public DateTimeOffset ImportedAt { get; set; }

    public int RowsRead { get; set; }
    public int OrdersAdded { get; set; }
    public int OrdersSkippedAsDuplicates { get; set; }
    public int ItemsAdded { get; set; }
    public int UnmatchedItems { get; set; }
    public int ProblemCount { get; set; }
}
