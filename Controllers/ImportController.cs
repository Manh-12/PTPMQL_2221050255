using System.Security.Claims;
using System.Xml;
using DocumentFormat.OpenXml.Packaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PTPMQL_MVC.Authorization;
using PTPMQL_MVC.Services;
using PTPMQL_MVC.ViewModels;

namespace PTPMQL_MVC.Controllers;

[Authorize(Policy = DynamicPermissionDefaults.PolicyName)]
public sealed class ImportController(ExcelImportService importService) : Controller
{
    [HttpGet]
    public IActionResult Index() => View(new ImportIndexViewModel
    {
        Tables = importService.GetTables()
    });

    [HttpGet]
    public IActionResult DownloadTemplate(string? tableKey)
    {
        try
        {
            var bytes = importService.CreateTemplate(tableKey ?? "");
            return File(bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Import_{tableKey}.xlsx");
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(ExcelImportService.MaxUploadBytes + 1024 * 1024)]
    public async Task<IActionResult> Upload(
        ImportIndexViewModel model,
        CancellationToken cancellationToken)
    {
        model.Tables = importService.GetTables();
        if (string.IsNullOrWhiteSpace(model.SelectedTableKey) ||
            model.File is null ||
            model.File.Length == 0)
        {
            ModelState.AddModelError("", "Vui lòng chọn bảng dữ liệu và tệp .xlsx.");
            if (IsAjaxRequest())
            {
                return BadRequest(new { success = false, message = "Vui lòng chọn bảng dữ liệu và tệp .xlsx." });
            }

            return View("Index", model);
        }

        if (model.File.Length > ExcelImportService.MaxUploadBytes)
        {
            ModelState.AddModelError("", "Dung lượng tệp tối đa là 10 MB.");
            if (IsAjaxRequest())
            {
                return BadRequest(new { success = false, message = "Dung lượng tệp tối đa là 10 MB." });
            }

            return View("Index", model);
        }

        try
        {
            await using var stream = model.File.OpenReadStream();
            var state = await importService.ValidateUploadAsync(
                model.SelectedTableKey,
                model.File.FileName,
                stream,
                CurrentUserId(),
                cancellationToken);
            if (IsAjaxRequest())
            {
                return Json(new
                {
                    success = true,
                    redirectUrl = Url.Action(nameof(Preview), new { sessionId = state.Id })
                });
            }

            return RedirectToAction(nameof(Preview), new { sessionId = state.Id });
        }
        catch (InvalidOperationException exception)
        {
            ModelState.AddModelError("", exception.Message);
            if (IsAjaxRequest())
            {
                return BadRequest(new { success = false, message = exception.Message });
            }

            return View("Index", model);
        }
        catch (KeyNotFoundException exception)
        {
            ModelState.AddModelError("", exception.Message);
            if (IsAjaxRequest())
            {
                return BadRequest(new { success = false, message = exception.Message });
            }

            return View("Index", model);
        }
        catch (Exception exception) when (
            exception is InvalidDataException or IOException or ArgumentException or
                XmlException or OpenXmlPackageException)
        {
            ModelState.AddModelError("", "Không thể đọc workbook. Hãy kiểm tra tệp .xlsx và thử lại.");
            if (IsAjaxRequest())
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Không thể đọc workbook. Hãy kiểm tra tệp .xlsx và thử lại."
                });
            }

            return View("Index", model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Preview(
        string? sessionId,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return BadRequest();
        }

        try
        {
            var state = importService.GetSession(sessionId, CurrentUserId());
            if (state.Result is not null)
            {
                return RedirectToAction(nameof(Result), new { sessionId });
            }

            var table = importService.GetTables().Single(item => item.Key == state.TableKey);
            const int pageSize = 100;
            var totalPages = Math.Max(1, (int)Math.Ceiling(state.Rows.Count / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);
            var model = new ImportPreviewViewModel
            {
                SessionId = state.Id,
                TableKey = state.TableKey,
                TableName = table.Name,
                FileName = state.FileName,
                UploadedAt = state.UploadedAt.LocalDateTime,
                TotalRows = state.Rows.Count,
                ValidRows = state.Rows.Count(row => row.Errors.Count == 0),
                ErrorRows = state.Rows.Count(row => row.Errors.Count > 0),
                ExistingRows = await importService.GetPreviewCountAsync(state, cancellationToken),
                CanOverwrite = table.CanOverwrite,
                Headers = state.Headers,
                Page = page,
                TotalPages = totalPages,
                Rows = state.Rows.Skip((page - 1) * pageSize).Take(pageSize).Select(row => new ImportPreviewRowViewModel
                {
                    ExcelRow = row.ExcelRow,
                    Values = row.Values,
                    Errors = row.Errors
                }).ToList()
            };
            return View(model);
        }
        catch (KeyNotFoundException exception)
        {
            TempData["ImportError"] = exception.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Append(
        ImportExecutionViewModel model,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await importService.ExecuteAsync(
                model.SessionId,
                CurrentUserId(),
                "Append",
                model.DuplicateHandling,
                model.SkipInvalidRows,
                confirmOverwrite: false,
                confirmationText: null,
                cancellationToken);
            result.ExecutedBy = User.Identity?.Name ?? CurrentUserId();
            if (IsAjaxRequest())
            {
                return Json(new
                {
                    success = true,
                    redirectUrl = Url.Action(nameof(Result), new { sessionId = result.SessionId })
                });
            }

            return RedirectToAction(nameof(Result), new { sessionId = result.SessionId });
        }
        catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException)
        {
            if (IsAjaxRequest())
            {
                return BadRequest(new { success = false, message = exception.Message });
            }

            TempData["ImportError"] = exception.Message;
            return RedirectToAction(nameof(Preview), new { sessionId = model.SessionId });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Overwrite(
        ImportExecutionViewModel model,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await importService.ExecuteAsync(
                model.SessionId,
                CurrentUserId(),
                "Overwrite",
                "Reject",
                skipInvalidRows: false,
                model.ConfirmOverwrite,
                model.ConfirmationText,
                cancellationToken);
            result.ExecutedBy = User.Identity?.Name ?? CurrentUserId();
            if (IsAjaxRequest())
            {
                return Json(new
                {
                    success = true,
                    redirectUrl = Url.Action(nameof(Result), new { sessionId = result.SessionId })
                });
            }

            return RedirectToAction(nameof(Result), new { sessionId = result.SessionId });
        }
        catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException)
        {
            if (IsAjaxRequest())
            {
                return BadRequest(new { success = false, message = exception.Message });
            }

            TempData["ImportError"] = exception.Message;
            return RedirectToAction(nameof(Preview), new { sessionId = model.SessionId });
        }
    }

    [HttpGet]
    public IActionResult Result(string? sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return BadRequest();
        }

        try
        {
            var state = importService.GetSession(sessionId, CurrentUserId());
            if (state.Result is null)
            {
                return RedirectToAction(nameof(Preview), new { sessionId });
            }

            return View(state.Result);
        }
        catch (KeyNotFoundException exception)
        {
            TempData["ImportError"] = exception.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpGet]
    public IActionResult DownloadErrorReport(string? sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return BadRequest();
        }

        try
        {
            var state = importService.GetSession(sessionId, CurrentUserId());
            if (!state.Rows.Any(row => row.Errors.Count > 0))
            {
                return NotFound();
            }

            return File(
                importService.CreateErrorReport(state),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Import_Loi_{state.TableKey}.xlsx");
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(exception.Message);
        }
    }

    private string CurrentUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("Không xác định được tài khoản hiện tại.");

    private bool IsAjaxRequest() =>
        string.Equals(
            Request.Headers.XRequestedWith,
            "XMLHttpRequest",
            StringComparison.OrdinalIgnoreCase);
}
