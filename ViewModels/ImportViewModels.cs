namespace PTPMQL_MVC.ViewModels;

public sealed class ImportIndexViewModel
{
    public IReadOnlyList<ImportTableViewModel> Tables { get; set; }
        = Array.Empty<ImportTableViewModel>();

    public string? SelectedTableKey { get; set; }
    public Microsoft.AspNetCore.Http.IFormFile? File { get; set; }
}

public sealed class ImportTableViewModel
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool CanOverwrite { get; set; }
}

public sealed class ImportPreviewViewModel
{
    public string SessionId { get; set; } = "";
    public string TableKey { get; set; } = "";
    public string TableName { get; set; } = "";
    public string FileName { get; set; } = "";
    public DateTime UploadedAt { get; set; }
    public int TotalRows { get; set; }
    public int ValidRows { get; set; }
    public int ErrorRows { get; set; }
    public int ExistingRows { get; set; }
    public bool CanOverwrite { get; set; }
    public IReadOnlyList<string> Headers { get; set; } = Array.Empty<string>();
    public int Page { get; set; }
    public int TotalPages { get; set; }
    public IReadOnlyList<ImportPreviewRowViewModel> Rows { get; set; }
        = Array.Empty<ImportPreviewRowViewModel>();
}

public sealed class ImportPreviewRowViewModel
{
    public int ExcelRow { get; set; }
    public Dictionary<string, string> Values { get; set; } = new();
    public IReadOnlyList<ImportErrorViewModel> Errors { get; set; }
        = Array.Empty<ImportErrorViewModel>();
    public bool IsValid => Errors.Count == 0;
}

public sealed class ImportErrorViewModel
{
    public int ExcelRow { get; set; }
    public string Column { get; set; } = "";
    public string Value { get; set; } = "";
    public string Message { get; set; } = "";
}

public sealed class ImportExecutionViewModel
{
    public string SessionId { get; set; } = "";
    public string Mode { get; set; } = "";
    public string DuplicateHandling { get; set; } = "Reject";
    public bool SkipInvalidRows { get; set; }
    public bool ConfirmOverwrite { get; set; }
    public string? ConfirmationText { get; set; }
}

public sealed class ImportResultViewModel
{
    public string SessionId { get; set; } = "";
    public string TableName { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Mode { get; set; } = "";
    public int TotalRows { get; set; }
    public int SucceededRows { get; set; }
    public int FailedRows { get; set; }
    public int SkippedRows { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime CompletedAt { get; set; }
    public string ExecutedBy { get; set; } = "";
    public IReadOnlyList<ImportErrorViewModel> Errors { get; set; }
        = Array.Empty<ImportErrorViewModel>();
}
