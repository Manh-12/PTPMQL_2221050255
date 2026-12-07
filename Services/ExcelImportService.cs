using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using PTPMQL_MVC.Data;
using PTPMQL_MVC.Models;
using PTPMQL_MVC.ViewModels;

namespace PTPMQL_MVC.Services;

public sealed class ExcelImportService(
    ApplicationDbContext db,
    ImportSessionStore sessionStore,
    ILogger<ExcelImportService> logger)
{
    public const long MaxUploadBytes = 10 * 1024 * 1024;
    private const int MaxDataRows = 10_000;

    private static readonly IReadOnlyDictionary<string, ImportTableDefinition> Definitions =
        new Dictionary<string, ImportTableDefinition>(StringComparer.Ordinal)
        {
            ["Products"] = new(
                "Products", "Sản phẩm", "Nhập sản phẩm và thông tin tồn kho.", true,
                [
                    new("Id", "Mã sản phẩm (tùy chọn; để trống để tự tăng)", true, "Số nguyên dương; để trống để hệ thống tự tạo."),
                    new("Name", "Tên sản phẩm", false, "Bắt buộc, tối đa 100 ký tự.", "Bình nước"),
                    new("Price", "Giá bán", false, "Bắt buộc, số >= 0.", "125000"),
                    new("Quantity", "Số lượng", false, "Bắt buộc, số nguyên >= 0.", "10"),
                    new("Description", "Mô tả", true, "Không bắt buộc.", "Bình giữ nhiệt 500ml")
                ]),
            ["Faculties"] = new(
                "Faculties", "Khoa", "Nhập danh mục khoa; chỉ ghi đè khi không có ngành tham chiếu.", true,
                [
                    new("FacultyId", "Mã khoa", false, "Bắt buộc, tối đa 10 ký tự.", "CNTT"),
                    new("FacultyName", "Tên khoa", false, "Bắt buộc, tối đa 150 ký tự.", "Khoa Công nghệ thông tin")
                ]),
            ["TrainingSystems"] = new(
                "TrainingSystems", "Hệ đào tạo", "Nhập danh mục hệ đào tạo; chỉ ghi đè khi không có sinh viên tham chiếu.", true,
                [
                    new("SystemCode", "Mã hệ", false, "Bắt buộc, tối đa 2 ký tự; nhập dạng văn bản để giữ số 0.", "21"),
                    new("SystemName", "Tên hệ đào tạo", false, "Bắt buộc, tối đa 100 ký tự.", "Đại học chính quy")
                ]),
            ["Majors"] = new(
                "Majors", "Ngành học", "Nhập ngành học theo mã khoa đã tồn tại.", true,
                [
                    new("MajorCode", "Mã ngành", false, "Bắt buộc, tối đa 2 ký tự; nhập dạng văn bản để giữ số 0.", "05"),
                    new("MajorName", "Tên ngành", false, "Bắt buộc, tối đa 150 ký tự.", "Công nghệ thông tin"),
                    new("FacultyId", "Mã khoa", false, "Bắt buộc; mã khoa phải tồn tại.", "CNTT")
                ]),
            ["Students"] = new(
                "Students", "Sinh viên", "Nhập sinh viên theo mã ngành và mã hệ đào tạo đã tồn tại.", true,
                [
                    new("StudentId", "Mã sinh viên", false, "Bắt buộc, đúng 10 ký tự; định dạng văn bản.", "2221050255"),
                    new("FullName", "Họ và tên", false, "Bắt buộc, tối đa 120 ký tự.", "Nguyễn Văn A"),
                    new("Address", "Địa chỉ", true, "Không bắt buộc, tối đa 250 ký tự.", "Hà Nội"),
                    new("AdmissionYear", "Năm tuyển sinh", false, "Số nguyên từ 2000 đến 2099.", "2022"),
                    new("SystemCode", "Mã hệ đào tạo", false, "Bắt buộc; mã hệ phải tồn tại.", "21"),
                    new("MajorCode", "Mã ngành", false, "Bắt buộc; mã ngành phải tồn tại.", "05")
                ])
        };

    public IReadOnlyList<ImportTableViewModel> GetTables() =>
        Definitions.Values
            .Select(definition => new ImportTableViewModel
            {
                Key = definition.Key,
                Name = definition.Name,
                Description = definition.Description,
                CanOverwrite = definition.CanOverwrite
            })
            .ToList();

    public async Task<int> GetCurrentCountAsync(string tableKey, CancellationToken cancellationToken) =>
        tableKey switch
        {
            "Products" => await db.Products.CountAsync(cancellationToken),
            "Students" => await db.Students.CountAsync(cancellationToken),
            "Faculties" => await db.Faculties.CountAsync(cancellationToken),
            "Majors" => await db.Majors.CountAsync(cancellationToken),
            "TrainingSystems" => await db.TrainingSystems.CountAsync(cancellationToken),
            _ => throw new InvalidOperationException("Bảng dữ liệu không được phép Import.")
        };

    public async Task<int> GetPreviewCountAsync(
        ImportSessionState state,
        CancellationToken cancellationToken)
    {
        state.ExpectedExistingRows ??=
            await GetCurrentCountAsync(state.TableKey, cancellationToken);
        return state.ExpectedExistingRows.Value;
    }

    public byte[] CreateTemplate(string tableKey)
    {
        var definition = GetDefinition(tableKey);
        using var workbook = new XLWorkbook();
        var data = workbook.Worksheets.Add("Data");
        for (var index = 0; index < definition.Columns.Count; index++)
        {
            var column = definition.Columns[index];
            data.Cell(1, index + 1).Value = column.Name;
            data.Cell(1, index + 1).Style.Font.Bold = true;
            data.Cell(1, index + 1).Style.Fill.BackgroundColor = XLColor.LightBlue;
            data.Column(index + 1).Width = Math.Clamp(column.Name.Length + 6, 16, 36);
            if (column.Name.Contains("Code", StringComparison.Ordinal) ||
                column.Name.EndsWith("Id", StringComparison.Ordinal))
            {
                data.Column(index + 1).Style.NumberFormat.Format = "@";
            }
        }

        data.SheetView.FreezeRows(1);
        data.Range(1, 1, 1, definition.Columns.Count).SetAutoFilter();

        var guide = workbook.Worksheets.Add("HuongDan");
        guide.Cell(1, 1).Value = $"Mẫu nhập dữ liệu: {definition.Name}";
        guide.Cell(1, 1).Style.Font.Bold = true;
        guide.Cell(2, 1).Value = "Tên cột";
        guide.Cell(2, 2).Value = "Bắt buộc";
        guide.Cell(2, 3).Value = "Quy tắc";
        guide.Cell(2, 4).Value = "Ví dụ";
        for (var index = 0; index < definition.Columns.Count; index++)
        {
            var column = definition.Columns[index];
            guide.Cell(index + 3, 1).Value = column.Name;
            guide.Cell(index + 3, 2).Value = column.Optional ? "Không" : "Có";
            guide.Cell(index + 3, 3).Value = column.Help;
            guide.Cell(index + 3, 4).Value = column.Example;
        }

        var guideEnd = definition.Columns.Count + 2;
        guide.Range(2, 1, guideEnd, 4).CreateTable();
        guide.Column(1).Width = 22;
        guide.Column(2).Width = 14;
        guide.Column(3).Width = 62;
        guide.Column(4).Width = 32;
        guide.Cell(guideEnd + 2, 1).Value =
            "Chỉ nhập dữ liệu ở sheet Data. Không đổi tên cột hoặc thêm cột; không nhập công thức.";
        guide.Range(guideEnd + 2, 1, guideEnd + 2, 4).Merge();
        guide.Range(guideEnd + 2, 1, guideEnd + 2, 4).Style.Alignment.WrapText = true;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public async Task<ImportSessionState> ValidateUploadAsync(
        string tableKey,
        string fileName,
        Stream fileStream,
        string userId,
        CancellationToken cancellationToken)
    {
        var definition = GetDefinition(tableKey);
        using var buffer = new MemoryStream();
        await fileStream.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length == 0 || buffer.Length > MaxUploadBytes)
        {
            throw new InvalidOperationException("Tệp rỗng hoặc vượt giới hạn 10 MB.");
        }

        var bytes = buffer.ToArray();
        if (bytes.Length < 4 || bytes[0] != (byte)'P' || bytes[1] != (byte)'K')
        {
            throw new InvalidOperationException("Tệp không phải workbook .xlsx hợp lệ.");
        }

        using (var archiveStream = new MemoryStream(bytes, writable: false))
        using (var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read))
        {
            if (archive.Entries.Count > 1_000)
            {
                throw new InvalidOperationException("Nội dung workbook vượt giới hạn xử lý an toàn.");
            }

            long expandedBytes = 0;
            foreach (var entry in archive.Entries)
            {
                if (entry.Length > 50L * 1024 * 1024 - expandedBytes)
                {
                    throw new InvalidOperationException("Nội dung workbook vượt giới hạn xử lý an toàn.");
                }

                expandedBytes += entry.Length;
            }

            if (archive.Entries.Any(entry =>
                entry.FullName.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("Không hỗ trợ workbook có macro.");
            }
        }

        using var workbookStream = new MemoryStream(bytes, writable: false);
        using var workbook = new XLWorkbook(workbookStream);
        var worksheet = workbook.Worksheets.FirstOrDefault(sheet =>
            string.Equals(sheet.Name, "Data", StringComparison.Ordinal));
        if (worksheet is null)
        {
            throw new InvalidOperationException("Workbook cần có worksheet tên 'Data'.");
        }

        var usedRange = worksheet.RangeUsed();
        if (usedRange is null)
        {
            throw new InvalidOperationException("Worksheet Data chưa có tiêu đề hoặc dữ liệu.");
        }

        if (usedRange.Cells().Any(cell => cell.HasFormula))
        {
            throw new InvalidOperationException("Không chấp nhận ô chứa công thức Excel.");
        }

        var headerRow = usedRange.FirstRow().RowNumber();
        var firstColumn = usedRange.FirstColumn().ColumnNumber();
        var columnCount = usedRange.ColumnCount();
        var actualHeaders = Enumerable.Range(0, columnCount)
            .Select(offset => worksheet.Cell(headerRow, firstColumn + offset).GetString().Trim())
            .ToArray();
        if (actualHeaders.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidOperationException("Header không được để trống.");
        }

        if (actualHeaders.Distinct(StringComparer.OrdinalIgnoreCase).Count() != actualHeaders.Length)
        {
            throw new InvalidOperationException("Header có tên cột bị trùng.");
        }

        var expectedHeaders = definition.Columns.Select(column => column.Name).ToArray();
        if (!actualHeaders.SequenceEqual(expectedHeaders, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Cấu trúc cột không đúng. Cần theo đúng thứ tự: {string.Join(", ", expectedHeaders)}.");
        }

        var firstDataRow = headerRow + 1;
        var lastDataRow = usedRange.LastRow().RowNumber();
        var dataRowCount = Math.Max(0, lastDataRow - headerRow);
        if (dataRowCount == 0)
        {
            throw new InvalidOperationException("Workbook không có dòng dữ liệu.");
        }

        if (dataRowCount > MaxDataRows)
        {
            throw new InvalidOperationException($"Tối đa {MaxDataRows:N0} dòng dữ liệu mỗi lần nhập.");
        }

        var state = new ImportSessionState(
            Convert.ToHexString(RandomNumberGenerator.GetBytes(24)),
            definition.Key,
            Path.GetFileName(fileName),
            userId,
            DateTimeOffset.UtcNow,
            definition.Columns.Select(column => column.Name).ToArray());

        for (var rowNumber = firstDataRow; rowNumber <= lastDataRow; rowNumber++)
        {
            var cells = Enumerable.Range(0, columnCount)
                .Select(offset => worksheet.Cell(rowNumber, firstColumn + offset))
                .ToArray();
            if (cells.All(cell => cell.IsEmpty()))
            {
                continue;
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var index = 0; index < actualHeaders.Length; index++)
            {
                values[actualHeaders[index]] = ReadCellValue(cells[index]);
            }

            var row = new ImportStoredRow(rowNumber, values);
            ValidateRequiredColumns(row, definition);
            try
            {
                row.Entity = CreateEntity(definition.Key, values);
                ValidateEntity(row, row.Entity);
            }
            catch (FormatException exception)
            {
                row.Errors.Add(new ImportErrorViewModel
                {
                    ExcelRow = rowNumber,
                    Column = exception.Data["Column"] as string ?? "",
                    Value = exception.Data["Value"] as string ?? "",
                    Message = exception.Message
                });
            }

            state.Rows.Add(row);
        }

        if (state.Rows.Count == 0)
        {
            throw new InvalidOperationException("Không tìm thấy dòng dữ liệu.");
        }

        await ValidateReferencesAsync(state, cancellationToken);
        await ValidateDuplicatesAsync(state, includeDatabase: true, cancellationToken);
        sessionStore.Add(state);
        return state;
    }

    public ImportSessionState GetSession(string sessionId, string userId) =>
        sessionStore.Get(sessionId, userId);

    public async Task<ImportResultViewModel> ExecuteAsync(
        string sessionId,
        string userId,
        string mode,
        string duplicateHandling,
        bool skipInvalidRows,
        bool confirmOverwrite,
        string? confirmationText,
        CancellationToken cancellationToken)
    {
        var state = GetSession(sessionId, userId);
        await state.ExecutionLock.WaitAsync(cancellationToken);
        try
        {
        if (state.CompletedAt is not null)
        {
            throw new InvalidOperationException("Phiên nhập này đã được thực hiện.");
        }

        if (mode is not ("Append" or "Overwrite"))
        {
            throw new InvalidOperationException("Phương thức nhập không hợp lệ.");
        }

        if (duplicateHandling is not ("Reject" or "Skip"))
        {
            throw new InvalidOperationException("Cách xử lý dữ liệu trùng không hợp lệ.");
        }

        var definition = GetDefinition(state.TableKey);
        if (mode == "Overwrite")
        {
            if (!definition.CanOverwrite)
            {
                throw new InvalidOperationException("Bảng này không cho phép ghi đè.");
            }

            if (!confirmOverwrite ||
                !string.Equals(confirmationText, definition.Key, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Để xác nhận, chọn đồng ý và nhập chính xác '{definition.Key}'.");
            }

        }
        var startedAt = DateTime.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await ValidateReferencesAsync(state, cancellationToken);
            await ValidateDuplicatesAsync(
                state,
                includeDatabase: mode == "Append",
                cancellationToken);

            var hasErrors = state.Rows.Any(row => row.Errors.Count > 0);
            if (mode == "Overwrite" && hasErrors)
            {
                throw new InvalidOperationException("Dữ liệu không còn hợp lệ; không có dữ liệu nào được ghi đè.");
            }

            if (mode == "Append" && hasErrors)
            {
                var hasDuplicate = state.Rows
                    .SelectMany(row => row.Errors)
                    .Any(IsDuplicateError);
                if (hasDuplicate && duplicateHandling == "Reject")
                {
                    throw new InvalidOperationException(
                        "Phát hiện dữ liệu trùng; không có dữ liệu nào được lưu. Chọn bỏ qua dòng trùng nếu phù hợp.");
                }

                if (!skipInvalidRows && state.Rows.Any(row =>
                    row.Errors.Any(error => !IsDuplicateError(error))))
                {
                    throw new InvalidOperationException(
                        "Preview còn dòng không hợp lệ. Chọn bỏ qua dòng lỗi hoặc sửa file và tải lên lại.");
                }
            }

            if (mode == "Overwrite")
            {
                await EnsureOverwriteSafeAsync(state.TableKey, cancellationToken);
                var existingCount = await GetCurrentCountAsync(state.TableKey, cancellationToken);
                if (state.ExpectedExistingRows is int expectedCount &&
                    expectedCount != existingCount)
                {
                    throw new InvalidOperationException(
                        "Dữ liệu hiện tại đã thay đổi sau Preview. Hãy tải tệp lên và kiểm tra lại trước khi ghi đè.");
                }

                await DeleteCurrentRowsAsync(state.TableKey, cancellationToken);
            }

            var rowsToSave = state.Rows
                .Where(row => row.Errors.Count == 0 && row.Entity is not null)
                .ToList();
            AddEntities(state.TableKey, rowsToSave);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var errors = state.Rows.SelectMany(row => row.Errors).ToList();
            var result = new ImportResultViewModel
            {
                SessionId = state.Id,
                TableName = definition.Name,
                FileName = state.FileName,
                Mode = mode == "Append" ? "Ghi bổ sung" : "Ghi đè",
                TotalRows = state.Rows.Count,
                SucceededRows = rowsToSave.Count,
                FailedRows = state.Rows.Count - rowsToSave.Count -
                    state.Rows.Count(row => row.Errors.Count > 0 && row.Errors.All(IsDuplicateError)),
                SkippedRows = state.Rows.Count(row =>
                    row.Errors.Count > 0 && row.Errors.All(IsDuplicateError)),
                StartedAt = startedAt,
                CompletedAt = DateTime.UtcNow,
                ExecutedBy = userId,
                Errors = errors
            };
            state.Result = result;
            state.CompletedAt = DateTimeOffset.UtcNow;
            foreach (var row in state.Rows)
            {
                row.Values.Clear();
                row.Entity = null;
            }

            return result;
        }
        catch (InvalidOperationException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        catch (DbUpdateException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogError(exception, "Database rejected Excel import for {TableKey}", state.TableKey);
            throw new InvalidOperationException(
                "Database từ chối dữ liệu nhập. Không có thay đổi nào được lưu; hãy kiểm tra khóa và dữ liệu tham chiếu.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        }
        finally
        {
            state.ExecutionLock.Release();
        }
    }

    public byte[] CreateErrorReport(ImportSessionState state)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Loi");
        sheet.Cell(1, 1).Value = "Dòng Excel";
        sheet.Cell(1, 2).Value = "Cột";
        sheet.Cell(1, 3).Value = "Giá trị";
        sheet.Cell(1, 4).Value = "Lỗi";
        var rowIndex = 2;
        foreach (var error in state.Rows.SelectMany(row => row.Errors))
        {
            sheet.Cell(rowIndex, 1).Value = error.ExcelRow;
            sheet.Cell(rowIndex, 2).Value = error.Column;
            sheet.Cell(rowIndex, 3).Value = error.Value;
            sheet.Cell(rowIndex, 4).Value = error.Message;
            rowIndex++;
        }

        sheet.Range(1, 1, Math.Max(1, rowIndex - 1), 4).CreateTable();
        sheet.Columns().AdjustToContents();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private async Task ValidateReferencesAsync(
        ImportSessionState state,
        CancellationToken cancellationToken)
    {
        if (state.TableKey == "Majors")
        {
            var keys = state.Rows
                .Where(row => row.Entity is Major)
                .Select(row => ((Major)row.Entity!).FacultyId)
                .Distinct()
                .ToArray();
            var existing = await db.Faculties
                .Where(faculty => keys.Contains(faculty.FacultyId))
                .Select(faculty => faculty.FacultyId)
                .ToHashSetAsync(cancellationToken);
            foreach (var row in state.Rows.Where(row => row.Entity is Major))
            {
                var entity = (Major)row.Entity!;
                RemoveErrors(row, "FacultyId", "Khoa không tồn tại");
                if (!existing.Contains(entity.FacultyId))
                {
                    AddError(row, "FacultyId", entity.FacultyId, "Mã khoa không tồn tại.");
                }
            }
        }
        else if (state.TableKey == "Students")
        {
            var systems = state.Rows
                .Where(row => row.Entity is Student)
                .Select(row => ((Student)row.Entity!).SystemCode)
                .Distinct()
                .ToArray();
            var majors = state.Rows
                .Where(row => row.Entity is Student)
                .Select(row => ((Student)row.Entity!).MajorCode)
                .Distinct()
                .ToArray();
            var existingSystems = await db.TrainingSystems
                .Where(item => systems.Contains(item.SystemCode))
                .Select(item => item.SystemCode)
                .ToHashSetAsync(cancellationToken);
            var existingMajors = await db.Majors
                .Where(item => majors.Contains(item.MajorCode))
                .Select(item => item.MajorCode)
                .ToHashSetAsync(cancellationToken);

            foreach (var row in state.Rows.Where(row => row.Entity is Student))
            {
                var entity = (Student)row.Entity!;
                RemoveErrors(row, "SystemCode", "Hệ đào tạo không tồn tại");
                RemoveErrors(row, "MajorCode", "Ngành không tồn tại");
                if (!existingSystems.Contains(entity.SystemCode))
                {
                    AddError(row, "SystemCode", entity.SystemCode, "Mã hệ đào tạo không tồn tại.");
                }

                if (!existingMajors.Contains(entity.MajorCode))
                {
                    AddError(row, "MajorCode", entity.MajorCode, "Mã ngành không tồn tại.");
                }
            }
        }
    }

    private async Task ValidateDuplicatesAsync(
        ImportSessionState state,
        bool includeDatabase,
        CancellationToken cancellationToken)
    {
        foreach (var row in state.Rows)
        {
            RemoveErrors(row, "", "trùng trong file");
            RemoveErrors(row, "", "tồn tại trong database");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in state.Rows.Where(row => row.Entity is not null))
        {
            var (key, value, column) = GetUniqueKey(state.TableKey, row.Entity!);
            if (key.Length == 0)
            {
                continue;
            }

            if (!seen.Add(key))
            {
                AddError(row, column, value, "Giá trị bị trùng trong file.");
            }
        }

        if (!includeDatabase)
        {
            return;
        }

        switch (state.TableKey)
        {
            case "Products":
            {
                var ids = state.Rows.Where(row => row.Entity is Product { Id: > 0 })
                    .Select(row => ((Product)row.Entity!).Id).Distinct().ToArray();
                var existing = await db.Products.Where(item => ids.Contains(item.Id))
                    .Select(item => item.Id).ToHashSetAsync(cancellationToken);
                foreach (var row in state.Rows.Where(row => row.Entity is Product { Id: > 0 }))
                {
                    var product = (Product)row.Entity!;
                    if (existing.Contains(product.Id))
                        AddError(row, "Id", product.Id.ToString(CultureInfo.InvariantCulture), "Mã sản phẩm đã tồn tại trong database.");
                }
                break;
            }
            case "Faculties":
            {
                var ids = state.Rows.Where(row => row.Entity is Faculty)
                    .Select(row => ((Faculty)row.Entity!).FacultyId).Distinct().ToArray();
                var existing = await db.Faculties.Where(item => ids.Contains(item.FacultyId))
                    .Select(item => item.FacultyId).ToHashSetAsync(cancellationToken);
                foreach (var row in state.Rows.Where(row => row.Entity is Faculty))
                {
                    var entity = (Faculty)row.Entity!;
                    if (existing.Contains(entity.FacultyId))
                        AddError(row, "FacultyId", entity.FacultyId, "Mã khoa đã tồn tại trong database.");
                }
                break;
            }
            case "TrainingSystems":
            {
                var ids = state.Rows.Where(row => row.Entity is TrainingSystem)
                    .Select(row => ((TrainingSystem)row.Entity!).SystemCode).Distinct().ToArray();
                var existing = await db.TrainingSystems.Where(item => ids.Contains(item.SystemCode))
                    .Select(item => item.SystemCode).ToHashSetAsync(cancellationToken);
                foreach (var row in state.Rows.Where(row => row.Entity is TrainingSystem))
                {
                    var entity = (TrainingSystem)row.Entity!;
                    if (existing.Contains(entity.SystemCode))
                        AddError(row, "SystemCode", entity.SystemCode, "Mã hệ đào tạo đã tồn tại trong database.");
                }
                break;
            }
            case "Majors":
            {
                var ids = state.Rows.Where(row => row.Entity is Major)
                    .Select(row => ((Major)row.Entity!).MajorCode).Distinct().ToArray();
                var existing = await db.Majors.Where(item => ids.Contains(item.MajorCode))
                    .Select(item => item.MajorCode).ToHashSetAsync(cancellationToken);
                foreach (var row in state.Rows.Where(row => row.Entity is Major))
                {
                    var entity = (Major)row.Entity!;
                    if (existing.Contains(entity.MajorCode))
                        AddError(row, "MajorCode", entity.MajorCode, "Mã ngành đã tồn tại trong database.");
                }
                break;
            }
            case "Students":
            {
                var ids = state.Rows.Where(row => row.Entity is Student)
                    .Select(row => ((Student)row.Entity!).StudentId).Distinct().ToArray();
                var existing = await db.Students.Where(item => ids.Contains(item.StudentId))
                    .Select(item => item.StudentId).ToHashSetAsync(cancellationToken);
                foreach (var row in state.Rows.Where(row => row.Entity is Student))
                {
                    var entity = (Student)row.Entity!;
                    if (existing.Contains(entity.StudentId))
                        AddError(row, "StudentId", entity.StudentId, "Mã sinh viên đã tồn tại trong database.");
                }
                break;
            }
        }
    }

    private async Task EnsureOverwriteSafeAsync(string tableKey, CancellationToken cancellationToken)
    {
        var blocked = tableKey switch
        {
            "Faculties" => await db.Majors.AnyAsync(cancellationToken),
            "Majors" => await db.Students.AnyAsync(cancellationToken),
            "TrainingSystems" => await db.Students.AnyAsync(cancellationToken),
            _ => false
        };
        if (blocked)
        {
            throw new InvalidOperationException(
                $"Không thể ghi đè {GetDefinition(tableKey).Name}: bản ghi hiện tại đang được bảng nghiệp vụ khác tham chiếu. Không có dữ liệu nào bị xóa.");
        }
    }

    private async Task DeleteCurrentRowsAsync(string tableKey, CancellationToken cancellationToken)
    {
        switch (tableKey)
        {
            case "Products":
                db.Products.RemoveRange(await db.Products.ToListAsync(cancellationToken));
                break;
            case "Students":
                db.Students.RemoveRange(await db.Students.ToListAsync(cancellationToken));
                break;
            case "Faculties":
                db.Faculties.RemoveRange(await db.Faculties.ToListAsync(cancellationToken));
                break;
            case "Majors":
                db.Majors.RemoveRange(await db.Majors.ToListAsync(cancellationToken));
                break;
            case "TrainingSystems":
                db.TrainingSystems.RemoveRange(await db.TrainingSystems.ToListAsync(cancellationToken));
                break;
            default:
                throw new InvalidOperationException("Bảng không được đăng ký để ghi đè.");
        }

        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    private void AddEntities(string tableKey, IEnumerable<ImportStoredRow> rows)
    {
        switch (tableKey)
        {
            case "Products": db.Products.AddRange(rows.Select(row => (Product)row.Entity!)); break;
            case "Students": db.Students.AddRange(rows.Select(row => (Student)row.Entity!)); break;
            case "Faculties": db.Faculties.AddRange(rows.Select(row => (Faculty)row.Entity!)); break;
            case "Majors": db.Majors.AddRange(rows.Select(row => (Major)row.Entity!)); break;
            case "TrainingSystems": db.TrainingSystems.AddRange(rows.Select(row => (TrainingSystem)row.Entity!)); break;
            default: throw new InvalidOperationException("Bảng không được đăng ký để nhập.");
        }
    }

    private static object CreateEntity(string tableKey, IReadOnlyDictionary<string, string> values) =>
        tableKey switch
        {
            "Products" => new Product
            {
                Id = ParseOptionalInt(values["Id"], "Id", values["Id"]),
                Name = values["Name"],
                Price = ParseDecimal(values["Price"], "Price"),
                Quantity = ParseInt(values["Quantity"], "Quantity"),
                Description = string.IsNullOrWhiteSpace(values["Description"]) ? null : values["Description"]
            },
            "Faculties" => new Faculty
            {
                FacultyId = values["FacultyId"],
                FacultyName = values["FacultyName"]
            },
            "TrainingSystems" => new TrainingSystem
            {
                SystemCode = values["SystemCode"],
                SystemName = values["SystemName"]
            },
            "Majors" => new Major
            {
                MajorCode = values["MajorCode"],
                MajorName = values["MajorName"],
                FacultyId = values["FacultyId"]
            },
            "Students" => new Student
            {
                StudentId = values["StudentId"],
                FullName = values["FullName"],
                Address = values["Address"],
                AdmissionYear = ParseInt(values["AdmissionYear"], "AdmissionYear"),
                SystemCode = values["SystemCode"],
                MajorCode = values["MajorCode"]
            },
            _ => throw new InvalidOperationException("Bảng không được đăng ký để nhập.")
        };

    private static void ValidateEntity(ImportStoredRow row, object entity)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(entity, new ValidationContext(entity), results, validateAllProperties: true);
        foreach (var result in results)
        {
            var member = result.MemberNames.FirstOrDefault() ?? "";
            row.Errors.Add(new ImportErrorViewModel
            {
                ExcelRow = row.ExcelRow,
                Column = member,
                Value = row.Values.TryGetValue(member, out var value) ? value : "",
                Message = result.ErrorMessage ?? "Giá trị không hợp lệ."
            });
        }

        if (entity is Student student && (student.AdmissionYear < 2000 || student.AdmissionYear > 2099))
        {
            AddError(row, "AdmissionYear", student.AdmissionYear.ToString(CultureInfo.InvariantCulture),
                "Năm tuyển sinh phải từ 2000 đến 2099.");
        }

        if (entity is Product product && product.Id < 0)
        {
            AddError(row, "Id", product.Id.ToString(CultureInfo.InvariantCulture),
                "Mã sản phẩm phải là số dương hoặc để trống.");
        }
    }

    private static void ValidateRequiredColumns(ImportStoredRow row, ImportTableDefinition definition)
    {
        foreach (var column in definition.Columns.Where(column => !column.Optional))
        {
            if (string.IsNullOrWhiteSpace(row.Values[column.Name]))
            {
                AddError(row, column.Name, "", "Trường bắt buộc không được để trống.");
            }
        }
    }

    private static (string Key, string Value, string Column) GetUniqueKey(string tableKey, object entity) =>
        tableKey switch
        {
            "Products" when entity is Product { Id: > 0 } item => ("Id:" + item.Id, item.Id.ToString(CultureInfo.InvariantCulture), "Id"),
            "Products" => ("", "", ""),
            "Students" when entity is Student item => ("StudentId:" + item.StudentId, item.StudentId, "StudentId"),
            "Faculties" when entity is Faculty item => ("FacultyId:" + item.FacultyId, item.FacultyId, "FacultyId"),
            "Majors" when entity is Major item => ("MajorCode:" + item.MajorCode, item.MajorCode, "MajorCode"),
            "TrainingSystems" when entity is TrainingSystem item => ("SystemCode:" + item.SystemCode, item.SystemCode, "SystemCode"),
            _ => ("", "", "")
        };

    private static void AddError(ImportStoredRow row, string column, string value, string message)
    {
        if (row.Errors.Any(error => error.Column == column && error.Message == message))
        {
            return;
        }

        row.Errors.Add(new ImportErrorViewModel
        {
            ExcelRow = row.ExcelRow,
            Column = column,
            Value = value.Length > 200 ? value[..200] : value,
            Message = message
        });
    }

    private static bool IsDuplicateError(ImportErrorViewModel error) =>
        error.Message.Contains("trùng", StringComparison.OrdinalIgnoreCase) ||
        error.Message.Contains("đã tồn tại", StringComparison.OrdinalIgnoreCase);

    private static void RemoveErrors(ImportStoredRow row, string column, string messageContains) =>
        row.Errors.RemoveAll(error =>
            (column.Length == 0 || error.Column == column) &&
            error.Message.Contains(messageContains, StringComparison.OrdinalIgnoreCase));

    private static string ReadCellValue(IXLCell cell)
    {
        if (cell.IsEmpty())
        {
            return "";
        }

        if (cell.DataType == XLDataType.Text)
        {
            return cell.GetString().Trim();
        }

        if (cell.DataType == XLDataType.Number)
        {
            return cell.GetFormattedString(CultureInfo.InvariantCulture).Trim();
        }

        if (cell.DataType == XLDataType.Boolean)
        {
            return cell.GetBoolean() ? "true" : "false";
        }

        return cell.GetFormattedString(CultureInfo.InvariantCulture).Trim();
    }

    private static int ParseOptionalInt(string value, string column, string raw)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return 0;
        }

        return ParseInt(value, column, raw);
    }

    private static int ParseInt(string value, string column, string? raw = null)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
        {
            return result;
        }

        throw CreateFormatException(column, raw ?? value, "Giá trị phải là số nguyên.");
    }

    private static decimal ParseDecimal(string value, string column)
    {
        if (decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var result) ||
            decimal.TryParse(value, NumberStyles.Number, CultureInfo.CurrentCulture, out result))
        {
            return result;
        }

        throw CreateFormatException(column, value, "Giá trị phải là số hợp lệ.");
    }

    private static FormatException CreateFormatException(string column, string value, string message)
    {
        var exception = new FormatException(message);
        exception.Data["Column"] = column;
        exception.Data["Value"] = value.Length > 200 ? value[..200] : value;
        return exception;
    }

    private static ImportTableDefinition GetDefinition(string tableKey) =>
        Definitions.TryGetValue(tableKey, out var definition)
            ? definition
            : throw new InvalidOperationException("Bảng dữ liệu không được phép Import.");
}

public sealed record ImportColumnDefinition(
    string Name,
    string Label,
    bool Optional,
    string Help,
    string Example = "");

public sealed record ImportTableDefinition(
    string Key,
    string Name,
    string Description,
    bool CanOverwrite,
    IReadOnlyList<ImportColumnDefinition> Columns);

public sealed class ImportSessionState(
    string id,
    string tableKey,
    string fileName,
    string ownerId,
    DateTimeOffset uploadedAt,
    IReadOnlyList<string> headers)
{
    public string Id { get; } = id;
    public string TableKey { get; } = tableKey;
    public string FileName { get; } = fileName;
    public string OwnerId { get; } = ownerId;
    public DateTimeOffset UploadedAt { get; } = uploadedAt;
    public IReadOnlyList<string> Headers { get; } = headers;
    public List<ImportStoredRow> Rows { get; } = new();
    public DateTimeOffset ExpiresAt { get; } = uploadedAt.AddMinutes(30);
    public DateTimeOffset? CompletedAt { get; set; }
    public ImportResultViewModel? Result { get; set; }
    public int? ExpectedExistingRows { get; set; }
    public SemaphoreSlim ExecutionLock { get; } = new(1, 1);
}

public sealed class ImportStoredRow(int excelRow, Dictionary<string, string> values)
{
    public int ExcelRow { get; } = excelRow;
    public Dictionary<string, string> Values { get; } = values;
    public object? Entity { get; set; }
    public List<ImportErrorViewModel> Errors { get; } = new();
}

public sealed class ImportSessionStore
{
    private readonly Dictionary<string, ImportSessionState> _sessions = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    public void Add(ImportSessionState state)
    {
        lock (_lock)
        {
            RemoveExpired();
            if (_sessions.Count >= 20 ||
                _sessions.Values.Count(session =>
                    session.OwnerId == state.OwnerId && session.CompletedAt is null) >= 3)
            {
                throw new InvalidOperationException(
                    "Đang có quá nhiều phiên Import chưa hết hạn. Hãy hoàn tất hoặc đợi phiên cũ hết hạn rồi thử lại.");
            }

            _sessions[state.Id] = state;
        }
    }

    public ImportSessionState Get(string sessionId, string userId)
    {
        lock (_lock)
        {
            RemoveExpired();
            if (!_sessions.TryGetValue(sessionId, out var state) ||
                !string.Equals(state.OwnerId, userId, StringComparison.Ordinal))
            {
                throw new KeyNotFoundException("Phiên Import không tồn tại, đã hết hạn hoặc không thuộc tài khoản hiện tại.");
            }

            return state;
        }
    }

    private void RemoveExpired()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var expiredId in _sessions
            .Where(item => item.Value.ExpiresAt <= now)
            .Select(item => item.Key)
            .ToArray())
        {
            _sessions.Remove(expiredId);
        }
    }
}
