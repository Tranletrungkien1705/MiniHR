using System.Data.Common;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MiniHR.Data;
using MiniHR.Services;
using VinaCore.Core.Data;

namespace MiniHR.Endpoints;

public static class HrStatutoryEssServiceExtensions
{
    public static IServiceCollection AddHrStatutoryEssSuite(this IServiceCollection services, string connectionString)
    {
        services.AddSingleton(new HrStatutoryEssStore(connectionString));
        return services;
    }

    public static RouteGroupBuilder MapHrStatutoryEssEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/hr-suite").AddEndpointFilter(MiniHR.Services.SessionTenant.HomeOnly).WithTags("HR Statutory · ESS · Payroll Locks · 05/QTT-TNCN").RequireAuthorization();

        group.MapGet("/summary", async (HrStatutoryEssStore store, CancellationToken ct) =>
        {
            var summary = await store.GetSummaryAsync(ct);
            return Results.Ok(summary);
        });

        group.MapGet("/statutory-params", async (HrStatutoryEssStore store, CancellationToken ct) =>
        {
            var item = await store.GetStatutoryParamsAsync(ct);
            return Results.Ok(item);
        });

        group.MapPut("/statutory-params", async (HttpContext http, HrStatutoryEssStore store, UpdateStatutoryParamsDto dto, CancellationToken ct) =>
        {
            if (EnforcePrivilegedRole(http, "Admin", "HR", "C&B", "CFO") is { } deny) return deny;
            if (dto.ReferenceSalary <= 0 || dto.BhxhCapMultiplier <= 0)
                return Results.BadRequest(new { error = "INVALID_PARAMS", message = "Mức tham chiếu và hệ số trần phải lớn hơn 0." });
            if (dto.MinWageRegion1 <= 0 || dto.MinWageRegion2 <= 0 || dto.MinWageRegion3 <= 0 || dto.MinWageRegion4 <= 0)
                return Results.BadRequest(new { error = "INVALID_MIN_WAGE", message = "Lương tối thiểu 4 vùng phải lớn hơn 0." });

            var actor = ResolveActor(http);
            var updated = await store.UpdateStatutoryParamsAsync(dto, actor, ct);
            return Results.Ok(updated);
        });

        group.MapGet("/d02-lt/export", async (HttpContext http, HrStatutoryEssStore store, string? period, string? format, CancellationToken ct) =>
        {
            if (!HrAccess.CanSeePay(http.User)) return Results.Forbid();
            var effPeriod = string.IsNullOrWhiteSpace(period) ? "2026-12" : period.Trim();
            var isTsv = string.Equals(format, "tsv", StringComparison.OrdinalIgnoreCase);
            var (content, fileName, contentType) = await store.BuildD02LtExportAsync(effPeriod, isTsv, ct);
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(content)).ToArray();
            return Results.File(bytes, contentType, fileName);
        });

        group.MapGet("/ess/requests", async (HrStatutoryEssStore store, string? employeeCode, string? type, string? status, string? q, CancellationToken ct) =>
        {
            var (items, counts, employees) = await store.ListEssRequestsAsync(employeeCode, type, status, q, ct);
            return Results.Ok(new { items, counts, employees });
        });

        group.MapPost("/ess/requests", async (HttpContext http, HrStatutoryEssStore store, CreateEssRequestDto dto, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(dto.EmployeeCode))
                return Results.BadRequest(new { error = "MISSING_EMPLOYEE", message = "Vui lòng chọn mã nhân viên." });
            if (string.IsNullOrWhiteSpace(dto.RequestType))
                return Results.BadRequest(new { error = "MISSING_TYPE", message = "Vui lòng chọn loại yêu cầu ESS." });
            if (string.IsNullOrWhiteSpace(dto.Title))
                return Results.BadRequest(new { error = "MISSING_TITLE", message = "Vui lòng nhập tiêu đề yêu cầu." });

            var created = await store.CreateEssRequestAsync(dto, ResolveActor(http), ct);
            return Results.Created($"/api/v1/hr-suite/ess/requests/{created.Id}", created);
        });

        group.MapPost("/ess/payslip/unlock", async (HttpContext http, HrStatutoryEssStore store, EmployeeSelfService ess, ITenantContext tenant, UnlockPayslipDto dto, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(dto.EmployeeCode) || string.IsNullOrWhiteSpace(dto.Pin))
                return Results.BadRequest(new { error = "MISSING_CREDENTIALS", message = "Cần nhập mã nhân viên và mã PIN cá nhân (4-6 chữ số)." });

            if (!Regex.IsMatch(dto.Pin.Trim(), @"^\d{4,6}$"))
                return Results.BadRequest(new { error = "INVALID_PIN_FORMAT", message = "Mã PIN phải gồm 4 đến 6 chữ số theo quy chuẩn bảo vệ dữ liệu NĐ 13/2023." });

            if (!HrAccess.CanSeePay(http.User)
                && !string.Equals((await ess.ResolveSelfEmployeeAsync(http.User, null, ct))?.Code, dto.EmployeeCode.Trim(), StringComparison.OrdinalIgnoreCase))
                return Results.Json(new { error = "NOT_SELF", message = "Chỉ được mở phiếu lương của chính mình." }, statusCode: StatusCodes.Status403Forbidden);

            var (ok, error, payslip) = await store.UnlockPersonalPayslipAsync(tenant.OrgId, dto.EmployeeCode.Trim(), dto.Pin.Trim(), dto.Period, ct);
            if (!ok)
                return Results.Json(new { error = "PIN_VERIFICATION_FAILED", message = error }, statusCode: StatusCodes.Status401Unauthorized);

            return Results.Ok(payslip);
        });

        group.MapGet("/payroll-locks", async (HttpContext http, HrStatutoryEssStore store, string? status, string? q, CancellationToken ct) =>
        {
            if (!HrAccess.CanSeePay(http.User)) return Results.Forbid();
            var items = await store.ListPayrollLocksAsync(status, q, ct);
            return Results.Ok(new { items, count = items.Count });
        });

        group.MapPost("/payroll-locks/{id}/approve-step", async (HttpContext http, HrStatutoryEssStore store, string id, ApprovePayrollStepDto? dto, CancellationToken ct) =>
        {
            if (EnforcePrivilegedRole(http, "Admin", "HR", "C&B", "CFO") is { } deny) return deny;
            var actor = ResolveActor(http);
            var (statusCode, error, updated, latestDiff) = await store.AdvancePayrollLockStepAsync(id, actor, dto?.Note, ct);
            if (statusCode == StatusCodes.Status404NotFound)
                return Results.NotFound(new { error = "NOT_FOUND", message = error });
            if (statusCode == StatusCodes.Status409Conflict)
                return Results.Conflict(new { error = "PAYROLL_IMMUTABLE_LOCKED", message = error });

            return Results.Ok(new { item = updated, latestAuditDiff = latestDiff });
        });

        group.MapGet("/payroll-locks/{id}/bank-batch", async (HttpContext http, HrStatutoryEssStore store, string id, string? bank, CancellationToken ct) =>
        {
            if (!HrAccess.CanSeePay(http.User)) return Results.Forbid();
            var bankCode = string.IsNullOrWhiteSpace(bank) ? "VCB" : bank.Trim().ToUpperInvariant();
            if (bankCode is not ("VCB" or "TCB" or "BIDV" or "MB"))
                return Results.BadRequest(new { error = "UNSUPPORTED_BANK", message = "Chỉ hỗ trợ định dạng lô ngân hàng VCB, TCB, BIDV hoặc MB." });

            var result = await store.BuildBankBatchExportAsync(id, bankCode, ct);
            if (result is null)
                return Results.NotFound(new { error = "NOT_FOUND", message = "Không tìm thấy kỳ lương tương ứng." });

            http.Response.Headers["X-Bank-Format"] = bankCode;
            if (!string.IsNullOrWhiteSpace(result.Value.LockHash))
                http.Response.Headers["X-Payroll-Lock-Hash"] = result.Value.LockHash;

            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(result.Value.Csv)).ToArray();
            return Results.File(bytes, "text/csv; charset=utf-8", result.Value.FileName);
        });

        group.MapGet("/pit-05qtt", async (HttpContext http, HrStatutoryEssStore store, int? year, string? status, string? q, CancellationToken ct) =>
        {
            if (!HrAccess.CanSeePay(http.User)) return Results.Forbid();
            var (items, summary) = await store.ListPitSettlementsAsync(year ?? 2026, status, q, ct);
            return Results.Ok(new { items, summary });
        });

        group.MapPost("/pit-05qtt/batch-issue-cert", async (HttpContext http, HrStatutoryEssStore store, BatchIssuePitCertDto? dto, CancellationToken ct) =>
        {
            if (EnforcePrivilegedRole(http, "Admin", "HR", "C&B", "CFO") is { } deny) return deny;
            var actor = ResolveActor(http);
            var res = await store.BatchIssuePitCertsAsync(dto?.Ids, dto?.TaxYear ?? 2026, dto?.Symbol, actor, ct);
            return Results.Ok(res);
        });

        return group;
    }

    private static IResult? EnforcePrivilegedRole(HttpContext http, params string[] allowedRoles)
    {
        var user = http.User;
        if (user?.Identity?.IsAuthenticated != true) return Results.Unauthorized();
        if (string.Equals(user.Identity.AuthenticationType, "ApiKey", StringComparison.Ordinal)) return null;
        var roles = user.Claims
            .Where(c => c.Type == "role" || c.Type == ClaimTypes.Role)
            .Select(c => c.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (roles.Contains("Guest")) return Results.Forbid();
        if (!allowedRoles.Any(r => roles.Contains(r)))
            return Results.Forbid();
        return null;
    }

    private static string ResolveActor(HttpContext http)
    {
        if (http.User.Identity?.IsAuthenticated == true)
        {
            var name = http.User.FindFirst("name")?.Value
                ?? http.User.FindFirst("email")?.Value
                ?? http.User.Identity.Name;
            if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
        }
        return "Hoàng Lan Hương (C&B)";
    }
}

public sealed record UpdateStatutoryParamsDto(
    decimal ReferenceSalary,
    int BhxhCapMultiplier,
    decimal MinWageRegion1,
    decimal MinWageRegion2,
    decimal MinWageRegion3,
    decimal MinWageRegion4,
    decimal EmpBhxhRate,
    decimal EmpBhytRate,
    decimal EmpBhtnRate,
    decimal ErBhxhRate,
    decimal ErBhytRate,
    decimal ErBhtnRate,
    decimal ErTradeUnionRate,
    bool MandatoryContract1MonthPlus,
    bool MandatoryPartTimeEligible,
    bool MandatoryHouseholdOwner,
    decimal PersonalDeduction,
    decimal DependentDeduction,
    string? EffectiveDate,
    string? LegalBasis,
    string? Note
);

public sealed record CreateEssRequestDto(
    string EmployeeCode,
    string RequestType,
    string Title,
    string? FromDate,
    string? ToDate,
    decimal Quantity,
    string? Reason
);

public sealed record UnlockPayslipDto(string EmployeeCode, string Pin, string? Period);

public sealed record ApprovePayrollStepDto(string? ActorName, string? Note);

public sealed record BatchIssuePitCertDto(List<string>? Ids, int? TaxYear, string? Symbol);

public sealed record AuditDiffEntryDto(
    string Id,
    string ActionLabel,
    string Actor,
    string ActorRole,
    string Timestamp,
    string Note,
    Dictionary<string, object?> Before,
    Dictionary<string, object?> After
);

public sealed record JournalLineDto(
    string LineNo,
    string DebitAccount,
    string CreditAccount,
    string Description,
    decimal Amount
);

public sealed record StatutoryParamsDto(
    string Id,
    string EffectiveDate,
    string LegalBasis,
    decimal ReferenceSalary,
    int BhxhCapMultiplier,
    decimal BhxhBhytCap,
    decimal MinWageRegion1,
    decimal MinWageRegion2,
    decimal MinWageRegion3,
    decimal MinWageRegion4,
    decimal BhtnCapRegion1,
    decimal BhtnCapRegion2,
    decimal BhtnCapRegion3,
    decimal BhtnCapRegion4,
    decimal EmpBhxhRate,
    decimal EmpBhytRate,
    decimal EmpBhtnRate,
    decimal EmpTotalRate,
    decimal ErBhxhRate,
    decimal ErBhytRate,
    decimal ErBhtnRate,
    decimal ErTradeUnionRate,
    decimal ErTotalRate,
    bool MandatoryContract1MonthPlus,
    bool MandatoryPartTimeEligible,
    bool MandatoryHouseholdOwner,
    decimal PersonalDeduction,
    decimal DependentDeduction,
    string UpdatedBy,
    string UpdatedAtUtc,
    List<AuditDiffEntryDto> AuditEntries
);

public sealed record EssRequestDto(
    string Id,
    string RequestCode,
    string EmployeeCode,
    string EmployeeName,
    string Department,
    string RequestType,
    string RequestTypeLabel,
    string Title,
    string FromDate,
    string ToDate,
    decimal Quantity,
    string Reason,
    string Status,
    string StatusLabel,
    string ReviewerName,
    string CreatedAtUtc
);

public sealed record PayrollLockDto(
    string Id,
    string Period,
    string Title,
    int EmployeeCount,
    decimal PrevGrossTotal,
    decimal GrossTotal,
    decimal VariancePct,
    bool VarianceAlert,
    decimal TotalBhxhEmp,
    decimal TotalBhxhEr,
    decimal TotalPitTax,
    decimal TotalNetPay,
    int ApprovalStep,
    string Status,
    string StatusLabel,
    bool IsImmutableLocked,
    string LockHash,
    string Step1By,
    string Step1AtUtc,
    string Step2By,
    string Step2AtUtc,
    string Step3By,
    string Step3AtUtc,
    List<JournalLineDto> AccountingJournal,
    List<AuditDiffEntryDto> AuditEntries
);

public sealed record PitBracketDetailDto(
    int Bracket,
    string Label,
    decimal RatePct,
    decimal TaxableSlice,
    decimal TaxAmount
);

public sealed record PitSettlementDto(
    string Id,
    int TaxYear,
    string EmployeeCode,
    string FullName,
    string TaxCode,
    string Cccd,
    string Department,
    int DependentsCount,
    decimal AnnualGrossIncome,
    decimal AnnualInsuranceDeduction,
    decimal PersonalDeductionAnnual,
    decimal DependentDeductionAnnual,
    decimal AnnualTaxableIncome,
    int HighestBracket,
    decimal AnnualPitPayable,
    decimal AnnualPitWithheld,
    decimal PitDifference,
    bool AuthorizeSettlement,
    string CertStatus,
    string CertSerial,
    string CertSymbol,
    string CertIssuedAtUtc,
    List<PitBracketDetailDto> Brackets
);

internal sealed record EmployeeDirectoryEntry(
    string Code,
    string FullName,
    string Department,
    string Position,
    string TaxCode,
    string Cccd,
    string SocialInsNo,
    string ContractType,
    int WageRegion,
    int DependentsCount,
    decimal BaseSalary,
    decimal Allowances,
    decimal OvertimePay,
    string BankName,
    string BankBranch,
    string BankAccountNo,
    string DemoPin,
    string PinSalt,
    string PinHash
);

public sealed class HrStatutoryEssStore : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private readonly VinaDbConnectionPool _pool;
    private readonly SemaphoreSlim _initGate = new(1, 1);
    private bool _initialized;

    private static readonly List<EmployeeDirectoryEntry> Directory = BuildDirectory();

    public HrStatutoryEssStore(string connectionString)
    {
        _pool = new VinaDbConnectionPool(connectionString);
    }

    private static List<EmployeeDirectoryEntry> BuildDirectory()
    {
        var raw = new (string Code, string Name, string Dept, string Pos, string Mst, string Cccd, string Bhxh, string Contract, int Region, int Deps, decimal BaseSal, decimal Allow, decimal Ot, string Bank, string Branch, string Acct, string Pin)[]
        {
            ("NV0001", "Nguyễn Văn An", "Kinh doanh", "Trưởng phòng KD", "8120000190", "001089012345", "7918000112", "HĐ không xác định thời hạn", 1, 1, 26_000_000m, 3_030_000m, 1_850_000m, "Vietcombank", "CN TP.HCM", "0071000000188", "123456"),
            ("NV0002", "Trần Thị Bình", "Kinh doanh", "Chuyên viên Kinh doanh", "8120000290", "079194023456", "7918000212", "HĐ xác định 24 tháng", 1, 0, 14_500_000m, 1_230_000m, 920_000m, "Techcombank", "CN Sài Gòn", "1903688000288", "246810"),
            ("NV0003", "Lê Hoàng Cường", "Kế toán Tài chính", "Kế toán trưởng", "8120000390", "001087034567", "7918000312", "HĐ không xác định thời hạn", 1, 1, 24_000_000m, 2_130_000m, 1_200_000m, "BIDV", "CN Bắc Sài Gòn", "3101000000388", "112233"),
            ("NV0004", "Phạm Thu Dung", "Kho vận & Giao nhận", "Thủ kho chính", "8120000490", "075195045678", "7918000412", "HĐ xác định 12 tháng", 2, 0, 11_500_000m, 1_430_000m, 1_100_000m, "MBBank", "CN Đồng Nai", "0680100000488", "334455"),
            ("NV0005", "Vũ Minh Đức", "Công nghệ Thông tin", "Kỹ sư Phần mềm", "8120000590", "001092056789", "7918000512", "HĐ không xác định thời hạn", 1, 1, 34_000_000m, 2_530_000m, 2_400_000m, "Vietcombank", "CN Thủ Đức", "0071000000588", "135790"),
            ("NV0006", "Hoàng Lan Hương", "Nhân sự & Hành chính", "Chuyên viên C&B", "8120000690", "079193067890", "7918000612", "HĐ xác định 36 tháng", 1, 0, 18_500_000m, 1_530_000m, 650_000m, "Techcombank", "CN Tân Bình", "1903688000688", "654321"),
            ("NV0007", "Đặng Quốc Khánh", "Kho vận & Giao nhận", "Điều phối Bán thời gian", "8120000790", "074098078901", "7918000712", "HĐ Bán thời gian >=1 tháng (BHXH 2024)", 2, 0, 6_200_000m, 730_000m, 420_000m, "MBBank", "CN Bình Dương", "0680100000788", "778899"),
            ("NV0008", "Bùi Ngọc Mai", "CSKH & Marketing", "Trưởng nhóm Digital", "8120000890", "079191089012", "7918000812", "HĐ không xác định thời hạn", 1, 1, 21_500_000m, 2_030_000m, 1_150_000m, "BIDV", "CN TP.HCM", "3101000000888", "889900"),
            ("NV0009", "Trịnh Minh Quân", "Ban Giám đốc", "Giám đốc Điều hành", "8120000990", "001082090123", "7918000912", "HĐ không xác định thời hạn", 1, 2, 58_000_000m, 5_230_000m, 0m, "Vietcombank", "CN Hội Sở", "0071000000988", "888888"),
            ("NV0010", "Ngô Phương Thảo", "Ban Giám đốc", "Phó Giám đốc Vận hành", "8120001090", "079186010124", "7918001012", "HĐ không xác định thời hạn", 1, 1, 44_000_000m, 4_430_000m, 0m, "Techcombank", "CN Sài Gòn", "1903688001088", "999999")
        };

        return raw.Select(r =>
        {
            var salt = $"vc-nd13-{r.Code}";
            var hash = ComputePinHash(r.Pin, salt);
            return new EmployeeDirectoryEntry(r.Code, r.Name, r.Dept, r.Pos, r.Mst, r.Cccd, r.Bhxh, r.Contract, r.Region, r.Deps, r.BaseSal, r.Allow, r.Ot, r.Bank, r.Branch, r.Acct, r.Pin, salt, hash);
        }).ToList();
    }

    private static string ComputePinHash(string pin, string salt)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{salt}:{pin}"));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static string ComputeSha256Hex(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public async Task EnsureInitializedAsync(CancellationToken ct = default)
    {
        if (_initialized) return;
        await _initGate.WaitAsync(ct);
        try
        {
            if (_initialized) return;
            await _pool.ExecuteAsync(async conn =>
            {
                var ddl = _pool.IsPostgreSql ? BuildPostgresDdl() : BuildSqliteDdl();
                await VinaSafeMigrator.ExecuteDdlAsync(conn, ddl, ct);
                await SeedIfEmptyAsync(conn, ct);
            }, ct);
            _initialized = true;
        }
        finally
        {
            _initGate.Release();
        }
    }

    private static string BuildSqliteDdl() => """
        CREATE TABLE IF NOT EXISTS "HrStatutoryParams" (
            "Id" TEXT PRIMARY KEY,
            "EffectiveDate" TEXT NOT NULL,
            "LegalBasis" TEXT NOT NULL,
            "ReferenceSalary" NUMERIC NOT NULL,
            "BhxhCapMultiplier" INTEGER NOT NULL,
            "MinWageRegion1" NUMERIC NOT NULL,
            "MinWageRegion2" NUMERIC NOT NULL,
            "MinWageRegion3" NUMERIC NOT NULL,
            "MinWageRegion4" NUMERIC NOT NULL,
            "EmpBhxhRate" NUMERIC NOT NULL,
            "EmpBhytRate" NUMERIC NOT NULL,
            "EmpBhtnRate" NUMERIC NOT NULL,
            "ErBhxhRate" NUMERIC NOT NULL,
            "ErBhytRate" NUMERIC NOT NULL,
            "ErBhtnRate" NUMERIC NOT NULL,
            "ErTradeUnionRate" NUMERIC NOT NULL,
            "MandatoryContract1MonthPlus" INTEGER NOT NULL,
            "MandatoryPartTimeEligible" INTEGER NOT NULL,
            "MandatoryHouseholdOwner" INTEGER NOT NULL,
            "PersonalDeduction" NUMERIC NOT NULL,
            "DependentDeduction" NUMERIC NOT NULL,
            "UpdatedBy" TEXT NOT NULL,
            "UpdatedAtUtc" TEXT NOT NULL,
            "AuditHistoryJson" TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS "HrEssRequests" (
            "Id" TEXT PRIMARY KEY,
            "RequestCode" TEXT NOT NULL,
            "EmployeeCode" TEXT NOT NULL,
            "EmployeeName" TEXT NOT NULL,
            "Department" TEXT NOT NULL,
            "RequestType" TEXT NOT NULL,
            "Title" TEXT NOT NULL,
            "FromDate" TEXT NOT NULL,
            "ToDate" TEXT NOT NULL,
            "Quantity" NUMERIC NOT NULL,
            "Reason" TEXT NOT NULL,
            "Status" TEXT NOT NULL,
            "ReviewerName" TEXT NOT NULL,
            "CreatedAtUtc" TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS "IX_HrEssRequests_Emp" ON "HrEssRequests" ("EmployeeCode");

        CREATE TABLE IF NOT EXISTS "HrPayrollApprovalLocks" (
            "Id" TEXT PRIMARY KEY,
            "Period" TEXT NOT NULL,
            "Title" TEXT NOT NULL,
            "EmployeeCount" INTEGER NOT NULL,
            "PrevGrossTotal" NUMERIC NOT NULL,
            "GrossTotal" NUMERIC NOT NULL,
            "VariancePct" NUMERIC NOT NULL,
            "VarianceAlert" INTEGER NOT NULL,
            "TotalBhxhEmp" NUMERIC NOT NULL,
            "TotalBhxhEr" NUMERIC NOT NULL,
            "TotalPitTax" NUMERIC NOT NULL,
            "TotalNetPay" NUMERIC NOT NULL,
            "ApprovalStep" INTEGER NOT NULL,
            "Status" TEXT NOT NULL,
            "IsImmutableLocked" INTEGER NOT NULL,
            "LockHash" TEXT NOT NULL,
            "Step1By" TEXT NOT NULL,
            "Step1AtUtc" TEXT NOT NULL,
            "Step2By" TEXT NOT NULL,
            "Step2AtUtc" TEXT NOT NULL,
            "Step3By" TEXT NOT NULL,
            "Step3AtUtc" TEXT NOT NULL,
            "AccountingJournalJson" TEXT NOT NULL,
            "AuditHistoryJson" TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS "IX_HrPayrollApprovalLocks_Period" ON "HrPayrollApprovalLocks" ("Period");

        CREATE TABLE IF NOT EXISTS "HrPitSettlement05Qtt" (
            "Id" TEXT PRIMARY KEY,
            "TaxYear" INTEGER NOT NULL,
            "EmployeeCode" TEXT NOT NULL,
            "FullName" TEXT NOT NULL,
            "TaxCode" TEXT NOT NULL,
            "Cccd" TEXT NOT NULL,
            "Department" TEXT NOT NULL,
            "DependentsCount" INTEGER NOT NULL,
            "AnnualGrossIncome" NUMERIC NOT NULL,
            "AnnualInsuranceDeduction" NUMERIC NOT NULL,
            "PersonalDeductionAnnual" NUMERIC NOT NULL,
            "DependentDeductionAnnual" NUMERIC NOT NULL,
            "AnnualTaxableIncome" NUMERIC NOT NULL,
            "HighestBracket" INTEGER NOT NULL,
            "AnnualPitPayable" NUMERIC NOT NULL,
            "AnnualPitWithheld" NUMERIC NOT NULL,
            "PitDifference" NUMERIC NOT NULL,
            "AuthorizeSettlement" INTEGER NOT NULL,
            "CertStatus" TEXT NOT NULL,
            "CertSerial" TEXT NOT NULL,
            "CertSymbol" TEXT NOT NULL,
            "CertIssuedAtUtc" TEXT NOT NULL,
            "BracketBreakdownJson" TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS "IX_HrPitSettlement05Qtt_Year" ON "HrPitSettlement05Qtt" ("TaxYear");
        """;

    private static string BuildPostgresDdl() => """
        CREATE TABLE IF NOT EXISTS "HrStatutoryParams" (
            "Id" VARCHAR(64) PRIMARY KEY,
            "EffectiveDate" VARCHAR(32) NOT NULL,
            "LegalBasis" TEXT NOT NULL,
            "ReferenceSalary" NUMERIC(18,2) NOT NULL,
            "BhxhCapMultiplier" INTEGER NOT NULL,
            "MinWageRegion1" NUMERIC(18,2) NOT NULL,
            "MinWageRegion2" NUMERIC(18,2) NOT NULL,
            "MinWageRegion3" NUMERIC(18,2) NOT NULL,
            "MinWageRegion4" NUMERIC(18,2) NOT NULL,
            "EmpBhxhRate" NUMERIC(6,2) NOT NULL,
            "EmpBhytRate" NUMERIC(6,2) NOT NULL,
            "EmpBhtnRate" NUMERIC(6,2) NOT NULL,
            "ErBhxhRate" NUMERIC(6,2) NOT NULL,
            "ErBhytRate" NUMERIC(6,2) NOT NULL,
            "ErBhtnRate" NUMERIC(6,2) NOT NULL,
            "ErTradeUnionRate" NUMERIC(6,2) NOT NULL,
            "MandatoryContract1MonthPlus" INTEGER NOT NULL,
            "MandatoryPartTimeEligible" INTEGER NOT NULL,
            "MandatoryHouseholdOwner" INTEGER NOT NULL,
            "PersonalDeduction" NUMERIC(18,2) NOT NULL,
            "DependentDeduction" NUMERIC(18,2) NOT NULL,
            "UpdatedBy" VARCHAR(128) NOT NULL,
            "UpdatedAtUtc" VARCHAR(64) NOT NULL,
            "AuditHistoryJson" TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS "HrEssRequests" (
            "Id" VARCHAR(64) PRIMARY KEY,
            "RequestCode" VARCHAR(64) NOT NULL,
            "EmployeeCode" VARCHAR(32) NOT NULL,
            "EmployeeName" VARCHAR(128) NOT NULL,
            "Department" VARCHAR(128) NOT NULL,
            "RequestType" VARCHAR(32) NOT NULL,
            "Title" VARCHAR(256) NOT NULL,
            "FromDate" VARCHAR(32) NOT NULL,
            "ToDate" VARCHAR(32) NOT NULL,
            "Quantity" NUMERIC(10,2) NOT NULL,
            "Reason" TEXT NOT NULL,
            "Status" VARCHAR(32) NOT NULL,
            "ReviewerName" VARCHAR(128) NOT NULL,
            "CreatedAtUtc" VARCHAR(64) NOT NULL
        );
        CREATE INDEX IF NOT EXISTS "IX_HrEssRequests_Emp" ON "HrEssRequests" ("EmployeeCode");

        CREATE TABLE IF NOT EXISTS "HrPayrollApprovalLocks" (
            "Id" VARCHAR(64) PRIMARY KEY,
            "Period" VARCHAR(16) NOT NULL,
            "Title" VARCHAR(256) NOT NULL,
            "EmployeeCount" INTEGER NOT NULL,
            "PrevGrossTotal" NUMERIC(18,2) NOT NULL,
            "GrossTotal" NUMERIC(18,2) NOT NULL,
            "VariancePct" NUMERIC(8,2) NOT NULL,
            "VarianceAlert" INTEGER NOT NULL,
            "TotalBhxhEmp" NUMERIC(18,2) NOT NULL,
            "TotalBhxhEr" NUMERIC(18,2) NOT NULL,
            "TotalPitTax" NUMERIC(18,2) NOT NULL,
            "TotalNetPay" NUMERIC(18,2) NOT NULL,
            "ApprovalStep" INTEGER NOT NULL,
            "Status" VARCHAR(64) NOT NULL,
            "IsImmutableLocked" INTEGER NOT NULL,
            "LockHash" VARCHAR(128) NOT NULL,
            "Step1By" VARCHAR(128) NOT NULL,
            "Step1AtUtc" VARCHAR(64) NOT NULL,
            "Step2By" VARCHAR(128) NOT NULL,
            "Step2AtUtc" VARCHAR(64) NOT NULL,
            "Step3By" VARCHAR(128) NOT NULL,
            "Step3AtUtc" VARCHAR(64) NOT NULL,
            "AccountingJournalJson" TEXT NOT NULL,
            "AuditHistoryJson" TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS "IX_HrPayrollApprovalLocks_Period" ON "HrPayrollApprovalLocks" ("Period");

        CREATE TABLE IF NOT EXISTS "HrPitSettlement05Qtt" (
            "Id" VARCHAR(64) PRIMARY KEY,
            "TaxYear" INTEGER NOT NULL,
            "EmployeeCode" VARCHAR(32) NOT NULL,
            "FullName" VARCHAR(128) NOT NULL,
            "TaxCode" VARCHAR(32) NOT NULL,
            "Cccd" VARCHAR(32) NOT NULL,
            "Department" VARCHAR(128) NOT NULL,
            "DependentsCount" INTEGER NOT NULL,
            "AnnualGrossIncome" NUMERIC(18,2) NOT NULL,
            "AnnualInsuranceDeduction" NUMERIC(18,2) NOT NULL,
            "PersonalDeductionAnnual" NUMERIC(18,2) NOT NULL,
            "DependentDeductionAnnual" NUMERIC(18,2) NOT NULL,
            "AnnualTaxableIncome" NUMERIC(18,2) NOT NULL,
            "HighestBracket" INTEGER NOT NULL,
            "AnnualPitPayable" NUMERIC(18,2) NOT NULL,
            "AnnualPitWithheld" NUMERIC(18,2) NOT NULL,
            "PitDifference" NUMERIC(18,2) NOT NULL,
            "AuthorizeSettlement" INTEGER NOT NULL,
            "CertStatus" VARCHAR(32) NOT NULL,
            "CertSerial" VARCHAR(64) NOT NULL,
            "CertSymbol" VARCHAR(32) NOT NULL,
            "CertIssuedAtUtc" VARCHAR(64) NOT NULL,
            "BracketBreakdownJson" TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS "IX_HrPitSettlement05Qtt_Year" ON "HrPitSettlement05Qtt" ("TaxYear");
        """;

    private static async Task<long> CountTableAsync(DbConnection conn, string table, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = table switch
        {
            "HrStatutoryParams" => """SELECT COUNT(1) FROM "HrStatutoryParams";""",
            "HrEssRequests" => """SELECT COUNT(1) FROM "HrEssRequests";""",
            "HrPayrollApprovalLocks" => """SELECT COUNT(1) FROM "HrPayrollApprovalLocks";""",
            "HrPitSettlement05Qtt" => """SELECT COUNT(1) FROM "HrPitSettlement05Qtt";""",
            _ => throw new ArgumentOutOfRangeException(nameof(table), table, "Unsupported table name.")
        };
        var v = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt64(v ?? 0);
    }

    private static async Task SeedIfEmptyAsync(DbConnection conn, CancellationToken ct)
    {
        if (await CountTableAsync(conn, "HrStatutoryParams", ct) == 0)
        {
            var initialAudit = new List<AuditDiffEntryDto>
            {
                new(
                    Id: "stat_init_2025",
                    ActionLabel: "Áp dụng Luật BHXH 41/2024/QH15",
                    Actor: "Hoàng Lan Hương",
                    ActorRole: "Chuyên viên C&B",
                    Timestamp: "2025-07-01T01:00:00Z",
                    Note: "Chuyển từ Lương cơ sở sang Mức tham chiếu 2.340.000đ, mở rộng đóng BHXH bắt buộc cho HĐ >= 1 tháng và nhân viên bán thời gian.",
                    Before: new Dictionary<string, object?>
                    {
                        ["referenceSalary"] = 1_800_000m,
                        ["bhxhBhytCap"] = 36_000_000m,
                        ["mandatoryContract1MonthPlus"] = true,
                        ["mandatoryPartTimeEligible"] = false,
                        ["mandatoryHouseholdOwner"] = false
                    },
                    After: new Dictionary<string, object?>
                    {
                        ["referenceSalary"] = 2_340_000m,
                        ["bhxhBhytCap"] = 46_800_000m,
                        ["mandatoryContract1MonthPlus"] = true,
                        ["mandatoryPartTimeEligible"] = true,
                        ["mandatoryHouseholdOwner"] = true
                    })
            };

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO "HrStatutoryParams" (
                    "Id","EffectiveDate","LegalBasis","ReferenceSalary","BhxhCapMultiplier",
                    "MinWageRegion1","MinWageRegion2","MinWageRegion3","MinWageRegion4",
                    "EmpBhxhRate","EmpBhytRate","EmpBhtnRate",
                    "ErBhxhRate","ErBhytRate","ErBhtnRate","ErTradeUnionRate",
                    "MandatoryContract1MonthPlus","MandatoryPartTimeEligible","MandatoryHouseholdOwner",
                    "PersonalDeduction","DependentDeduction","UpdatedBy","UpdatedAtUtc","AuditHistoryJson"
                ) VALUES (
                    @id,@eff,@basis,@refSal,@mult,
                    @r1,@r2,@r3,@r4,
                    @ebhxh,@ebhyt,@ebhtn,
                    @erbhxh,@erbhyt,@erbhtn,@ertu,
                    @m1m,@mpt,@mhh,
                    @pd,@dd,@uby,@uat,@audit
                );
                """;
            VinaDbUtil.AddParameter(cmd, "@id", "vn-2025-2026");
            VinaDbUtil.AddParameter(cmd, "@eff", "2025-07-01");
            VinaDbUtil.AddParameter(cmd, "@basis", "Luật BHXH 41/2024/QH15 (hiệu lực 01/07/2025) · NĐ 74/2024/NĐ-CP · NĐ 70/2025/NĐ-CP");
            VinaDbUtil.AddParameter(cmd, "@refSal", 2_340_000m);
            VinaDbUtil.AddParameter(cmd, "@mult", 20);
            VinaDbUtil.AddParameter(cmd, "@r1", 4_960_000m);
            VinaDbUtil.AddParameter(cmd, "@r2", 4_410_000m);
            VinaDbUtil.AddParameter(cmd, "@r3", 3_860_000m);
            VinaDbUtil.AddParameter(cmd, "@r4", 3_450_000m);
            VinaDbUtil.AddParameter(cmd, "@ebhxh", 8.0m);
            VinaDbUtil.AddParameter(cmd, "@ebhyt", 1.5m);
            VinaDbUtil.AddParameter(cmd, "@ebhtn", 1.0m);
            VinaDbUtil.AddParameter(cmd, "@erbhxh", 17.5m);
            VinaDbUtil.AddParameter(cmd, "@erbhyt", 3.0m);
            VinaDbUtil.AddParameter(cmd, "@erbhtn", 1.0m);
            VinaDbUtil.AddParameter(cmd, "@ertu", 2.0m);
            VinaDbUtil.AddParameter(cmd, "@m1m", 1);
            VinaDbUtil.AddParameter(cmd, "@mpt", 1);
            VinaDbUtil.AddParameter(cmd, "@mhh", 1);
            VinaDbUtil.AddParameter(cmd, "@pd", 11_000_000m);
            VinaDbUtil.AddParameter(cmd, "@dd", 4_400_000m);
            VinaDbUtil.AddParameter(cmd, "@uby", "Hoàng Lan Hương (C&B)");
            VinaDbUtil.AddParameter(cmd, "@uat", "2026-12-01T02:00:00Z");
            VinaDbUtil.AddParameter(cmd, "@audit", JsonSerializer.Serialize(initialAudit, JsonOpts));
            await cmd.ExecuteNonQueryAsync(ct);
        }

        if (await CountTableAsync(conn, "HrEssRequests", ct) == 0)
        {
            var seeds = new (string Id, string Code, string EmpCode, string Type, string Title, string From, string To, decimal Qty, string Reason, string Status, string Reviewer, string Created)[]
            {
                ("ess-001", "ESS-2026-001", "NV0002", "LEAVE", "Xin nghỉ phép năm cuối quý 4", "2026-12-21", "2026-12-22", 2m, "Về quê giải quyết việc gia đình", "PENDING", "Nguyễn Văn An", "2026-12-14T02:30:00Z"),
                ("ess-002", "ESS-2026-002", "NV0005", "OT", "Đăng ký OT triển khai nâng cấp Core ERP", "2026-12-18", "2026-12-18", 4m, "Triển khai bản vá quyết toán 05/QTT-TNCN ngoài giờ hành chính", "APPROVED", "Trịnh Minh Quân", "2026-12-13T08:15:00Z"),
                ("ess-003", "ESS-2026-003", "NV0001", "PIT_CERT_ND70", "Tải chứng từ khấu trừ thuế TNCN điện tử NĐ 70/2025", "2026-01-01", "2026-12-31", 1m, "Phục vụ tự quyết toán thuế TNCN cá nhân trên eTax Mobile", "ISSUED", "Lê Hoàng Cường", "2026-12-12T04:00:00Z"),
                ("ess-004", "ESS-2026-004", "NV0004", "OT", "Làm thêm giờ kiểm kê kho cuối năm", "2026-12-19", "2026-12-19", 6m, "Kiểm kê tồn kho chốt sổ kế toán tháng 12", "PENDING", "Ngô Phương Thảo", "2026-12-15T06:45:00Z"),
                ("ess-005", "ESS-2026-005", "NV0008", "LEAVE", "Xin nghỉ phép chăm con nhỏ ốm", "2026-12-16", "2026-12-17", 1.5m, "Có giấy xác nhận khám bệnh hưởng chế độ BHXH", "APPROVED", "Nguyễn Văn An", "2026-12-11T09:10:00Z"),
                ("ess-006", "ESS-2026-006", "NV0006", "PIT_CERT_ND70", "Đề nghị cấp chứng từ khấu trừ TNCN điện tử năm 2026", "2026-01-01", "2026-12-31", 1m, "Lưu hồ sơ chứng minh thu nhập ngân hàng", "PENDING", "Lê Hoàng Cường", "2026-12-15T09:20:00Z"),
                ("ess-007", "ESS-2026-007", "NV0007", "LEAVE", "Nghỉ phép không lương 1 ngày (HĐ bán thời gian)", "2026-12-23", "2026-12-23", 1m, "Thi kết thúc học phần tại trường", "PENDING", "Phạm Thu Dung", "2026-12-16T01:40:00Z"),
                ("ess-008", "ESS-2026-008", "NV0009", "PIT_CERT_ND70", "Xuất chứng từ khấu trừ TNCN điện tử NĐ 70 (ký số)", "2026-01-01", "2026-12-31", 1m, "Quyết toán thuế thu nhập cá nhân năm 2026", "ISSUED", "Lê Hoàng Cường", "2026-12-10T03:00:00Z")
            };

            foreach (var s in seeds)
            {
                var emp = Directory.First(e => e.Code == s.EmpCode);
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO "HrEssRequests" (
                        "Id","RequestCode","EmployeeCode","EmployeeName","Department","RequestType",
                        "Title","FromDate","ToDate","Quantity","Reason","Status","ReviewerName","CreatedAtUtc"
                    ) VALUES (
                        @id,@code,@ec,@en,@dept,@type,@title,@fd,@td,@qty,@rsn,@st,@rev,@cat
                    );
                    """;
                VinaDbUtil.AddParameter(cmd, "@id", s.Id);
                VinaDbUtil.AddParameter(cmd, "@code", s.Code);
                VinaDbUtil.AddParameter(cmd, "@ec", emp.Code);
                VinaDbUtil.AddParameter(cmd, "@en", emp.FullName);
                VinaDbUtil.AddParameter(cmd, "@dept", emp.Department);
                VinaDbUtil.AddParameter(cmd, "@type", s.Type);
                VinaDbUtil.AddParameter(cmd, "@title", s.Title);
                VinaDbUtil.AddParameter(cmd, "@fd", s.From);
                VinaDbUtil.AddParameter(cmd, "@td", s.To);
                VinaDbUtil.AddParameter(cmd, "@qty", s.Qty);
                VinaDbUtil.AddParameter(cmd, "@rsn", s.Reason);
                VinaDbUtil.AddParameter(cmd, "@st", s.Status);
                VinaDbUtil.AddParameter(cmd, "@rev", s.Reviewer);
                VinaDbUtil.AddParameter(cmd, "@cat", s.Created);
                await cmd.ExecuteNonQueryAsync(ct);
            }
        }

        if (await CountTableAsync(conn, "HrPayrollApprovalLocks", ct) == 0)
        {
            var runs = new (string Id, string Period, string Title, int EmpCnt, decimal PrevGross, decimal Gross, decimal BhxhEmp, decimal BhxhEr, decimal Pit, decimal Net, int Step, string Step1At, string Step2By, string Step2At, string Step3By, string Step3At)[]
            {
                ("prl-2026-09", "2026-09", "Bảng lương chính thức Tháng 09/2026", 28, 542_000_000m, 551_500_000m, 53_865_000m, 120_555_000m, 26_420_000m, 471_215_000m, 3, "2026-09-28T03:10:00Z", "Lê Hoàng Cường (KTT)", "2026-09-29T04:20:00Z", "Trịnh Minh Quân (GĐ)", "2026-09-30T07:05:00Z"),
                ("prl-2026-10", "2026-10", "Bảng lương chính thức Tháng 10/2026", 28, 551_500_000m, 564_200_000m, 54_705_000m, 122_435_000m, 28_110_000m, 481_385_000m, 3, "2026-10-28T02:45:00Z", "Lê Hoàng Cường (KTT)", "2026-10-29T06:10:00Z", "Trịnh Minh Quân (GĐ)", "2026-10-30T08:15:00Z"),
                ("prl-2026-11", "2026-11", "Bảng lương chính thức Tháng 11/2026", 28, 564_200_000m, 589_600_000m, 55_965_000m, 125_255_000m, 31_480_000m, 502_155_000m, 2, "2026-11-28T03:00:00Z", "Lê Hoàng Cường (KTT)", "2026-11-29T05:30:00Z", "", ""),
                ("prl-2026-12", "2026-12", "Bảng lương & Thưởng Quý 4 Tháng 12/2026", 28, 589_600_000m, 682_400_000m, 56_805_000m, 127_135_000m, 46_920_000m, 578_675_000m, 1, "2026-12-16T02:00:00Z", "", "", "", "")
            };

            foreach (var r in runs)
            {
                var variancePct = r.PrevGross > 0 ? Math.Round((r.Gross - r.PrevGross) * 100m / r.PrevGross, 2) : 0m;
                var varianceAlert = Math.Abs(variancePct) > 10m;
                var isLocked = r.Step >= 3;
                var status = MapStepStatus(r.Step);
                var lockHash = isLocked
                    ? ComputeSha256Hex($"{r.Id}|{r.Period}|{r.Gross:F0}|{r.Net:F0}|{r.BhxhEmp:F0}|{r.Pit:F0}|{r.Step3By}|{r.Step3At}")
                    : "";
                var journal = BuildJournalLines(r.Period, r.Gross, r.BhxhEmp, r.BhxhEr, r.Pit, r.Net);
                var audits = BuildSeedPayrollAudit(r.Period, r.Step, variancePct, varianceAlert, lockHash, r.Step1At, r.Step2By, r.Step2At, r.Step3By, r.Step3At);

                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO "HrPayrollApprovalLocks" (
                        "Id","Period","Title","EmployeeCount","PrevGrossTotal","GrossTotal","VariancePct","VarianceAlert",
                        "TotalBhxhEmp","TotalBhxhEr","TotalPitTax","TotalNetPay",
                        "ApprovalStep","Status","IsImmutableLocked","LockHash",
                        "Step1By","Step1AtUtc","Step2By","Step2AtUtc","Step3By","Step3AtUtc",
                        "AccountingJournalJson","AuditHistoryJson"
                    ) VALUES (
                        @id,@per,@title,@cnt,@pg,@g,@vp,@va,
                        @be,@ber,@pit,@net,
                        @step,@st,@lk,@lh,
                        @s1b,@s1a,@s2b,@s2a,@s3b,@s3a,
                        @jj,@aj
                    );
                    """;
                VinaDbUtil.AddParameter(cmd, "@id", r.Id);
                VinaDbUtil.AddParameter(cmd, "@per", r.Period);
                VinaDbUtil.AddParameter(cmd, "@title", r.Title);
                VinaDbUtil.AddParameter(cmd, "@cnt", r.EmpCnt);
                VinaDbUtil.AddParameter(cmd, "@pg", r.PrevGross);
                VinaDbUtil.AddParameter(cmd, "@g", r.Gross);
                VinaDbUtil.AddParameter(cmd, "@vp", variancePct);
                VinaDbUtil.AddParameter(cmd, "@va", varianceAlert ? 1 : 0);
                VinaDbUtil.AddParameter(cmd, "@be", r.BhxhEmp);
                VinaDbUtil.AddParameter(cmd, "@ber", r.BhxhEr);
                VinaDbUtil.AddParameter(cmd, "@pit", r.Pit);
                VinaDbUtil.AddParameter(cmd, "@net", r.Net);
                VinaDbUtil.AddParameter(cmd, "@step", r.Step);
                VinaDbUtil.AddParameter(cmd, "@st", status);
                VinaDbUtil.AddParameter(cmd, "@lk", isLocked ? 1 : 0);
                VinaDbUtil.AddParameter(cmd, "@lh", lockHash);
                VinaDbUtil.AddParameter(cmd, "@s1b", "Hoàng Lan Hương (HR C&B)");
                VinaDbUtil.AddParameter(cmd, "@s1a", r.Step1At);
                VinaDbUtil.AddParameter(cmd, "@s2b", r.Step2By);
                VinaDbUtil.AddParameter(cmd, "@s2a", r.Step2At);
                VinaDbUtil.AddParameter(cmd, "@s3b", r.Step3By);
                VinaDbUtil.AddParameter(cmd, "@s3a", r.Step3At);
                VinaDbUtil.AddParameter(cmd, "@jj", JsonSerializer.Serialize(journal, JsonOpts));
                VinaDbUtil.AddParameter(cmd, "@aj", JsonSerializer.Serialize(audits, JsonOpts));
                await cmd.ExecuteNonQueryAsync(ct);
            }
        }

        if (await CountTableAsync(conn, "HrPitSettlement05Qtt", ct) == 0)
        {
            int certCounter = 1;
            for (int idx = 0; idx < Directory.Count; idx++)
            {
                var emp = Directory[idx];
                var annualGross = (emp.BaseSalary + emp.Allowances + emp.OvertimePay) * 12m + (emp.BaseSalary); // 13 tháng gồm thưởng Tết
                var bhxhBase = Math.Min(emp.BaseSalary, 46_800_000m);
                var annualIns = Math.Round(bhxhBase * 0.105m * 12m, 0);
                var personalAnnual = 11_000_000m * 12m; // 132,000,000
                var dependentAnnual = emp.DependentsCount * 4_400_000m * 12m;
                var mealExemptAnnual = 730_000m * 12m;
                var taxableAnnual = Math.Max(0m, annualGross - mealExemptAnnual - annualIns - personalAnnual - dependentAnnual);
                var (pitPayable, highestBracket, brackets) = CalculateAnnualPit7Brackets(taxableAnnual);
                var pitWithheld = Math.Max(0m, Math.Round(pitPayable * (idx % 3 == 0 ? 1.03m : idx % 3 == 1 ? 0.97m : 1.0m), 0));
                var diff = pitPayable - pitWithheld;
                var isIssued = idx < 3;
                var serial = isIssued ? $"CT-ND70-2026-{certCounter++:000000}" : "";
                var issuedAt = isIssued ? "2026-12-12T04:00:00Z" : "";

                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO "HrPitSettlement05Qtt" (
                        "Id","TaxYear","EmployeeCode","FullName","TaxCode","Cccd","Department","DependentsCount",
                        "AnnualGrossIncome","AnnualInsuranceDeduction","PersonalDeductionAnnual","DependentDeductionAnnual",
                        "AnnualTaxableIncome","HighestBracket","AnnualPitPayable","AnnualPitWithheld","PitDifference",
                        "AuthorizeSettlement","CertStatus","CertSerial","CertSymbol","CertIssuedAtUtc","BracketBreakdownJson"
                    ) VALUES (
                        @id,@yr,@ec,@fn,@mst,@cccd,@dept,@deps,
                        @ag,@ains,@pd,@dd,
                        @atx,@hb,@apay,@awh,@diff,
                        @auth,@cst,@cser,@csym,@ciat,@bj
                    );
                    """;
                VinaDbUtil.AddParameter(cmd, "@id", $"pit-2026-{emp.Code.ToLowerInvariant()}");
                VinaDbUtil.AddParameter(cmd, "@yr", 2026);
                VinaDbUtil.AddParameter(cmd, "@ec", emp.Code);
                VinaDbUtil.AddParameter(cmd, "@fn", emp.FullName);
                VinaDbUtil.AddParameter(cmd, "@mst", emp.TaxCode);
                VinaDbUtil.AddParameter(cmd, "@cccd", emp.Cccd);
                VinaDbUtil.AddParameter(cmd, "@dept", emp.Department);
                VinaDbUtil.AddParameter(cmd, "@deps", emp.DependentsCount);
                VinaDbUtil.AddParameter(cmd, "@ag", annualGross);
                VinaDbUtil.AddParameter(cmd, "@ains", annualIns);
                VinaDbUtil.AddParameter(cmd, "@pd", personalAnnual);
                VinaDbUtil.AddParameter(cmd, "@dd", dependentAnnual);
                VinaDbUtil.AddParameter(cmd, "@atx", taxableAnnual);
                VinaDbUtil.AddParameter(cmd, "@hb", highestBracket);
                VinaDbUtil.AddParameter(cmd, "@apay", pitPayable);
                VinaDbUtil.AddParameter(cmd, "@awh", pitWithheld);
                VinaDbUtil.AddParameter(cmd, "@diff", diff);
                VinaDbUtil.AddParameter(cmd, "@auth", idx % 4 != 3 ? 1 : 0);
                VinaDbUtil.AddParameter(cmd, "@cst", isIssued ? "ISSUED" : "PENDING");
                VinaDbUtil.AddParameter(cmd, "@cser", serial);
                VinaDbUtil.AddParameter(cmd, "@csym", "1C26TVC");
                VinaDbUtil.AddParameter(cmd, "@ciat", issuedAt);
                VinaDbUtil.AddParameter(cmd, "@bj", JsonSerializer.Serialize(brackets, JsonOpts));
                await cmd.ExecuteNonQueryAsync(ct);
            }
        }
    }

    private static (decimal TotalTax, int HighestBracket, List<PitBracketDetailDto> Brackets) CalculateAnnualPit7Brackets(decimal annualTaxable)
    {
        var tiers = new (int No, decimal Low, decimal High, decimal Rate, string Label)[]
        {
            (1, 0m, 60_000_000m, 0.05m, "Bậc 1 (đến 60 triệu/năm · 5%)"),
            (2, 60_000_000m, 120_000_000m, 0.10m, "Bậc 2 (60 – 120 triệu/năm · 10%)"),
            (3, 120_000_000m, 216_000_000m, 0.15m, "Bậc 3 (120 – 216 triệu/năm · 15%)"),
            (4, 216_000_000m, 384_000_000m, 0.20m, "Bậc 4 (216 – 384 triệu/năm · 20%)"),
            (5, 384_000_000m, 624_000_000m, 0.25m, "Bậc 5 (384 – 624 triệu/năm · 25%)"),
            (6, 624_000_000m, 960_000_000m, 0.30m, "Bậc 6 (624 – 960 triệu/năm · 30%)"),
            (7, 960_000_000m, decimal.MaxValue, 0.35m, "Bậc 7 (trên 960 triệu/năm · 35%)")
        };

        decimal total = 0m;
        int highest = 0;
        var list = new List<PitBracketDetailDto>();
        foreach (var t in tiers)
        {
            if (annualTaxable <= t.Low) break;
            var slice = Math.Min(annualTaxable, t.High) - t.Low;
            var tax = Math.Round(slice * t.Rate, 0);
            total += tax;
            highest = t.No;
            list.Add(new PitBracketDetailDto(t.No, t.Label, t.Rate * 100m, slice, tax));
        }
        return (total, highest, list);
    }

    private static List<JournalLineDto> BuildJournalLines(string period, decimal gross, decimal bhxhEmp, decimal bhxhEr, decimal pit, decimal net) =>
    [
        new("1", "6421", "3341", $"Hạch toán quỹ lương Gross phải trả NLĐ kỳ {period}", gross),
        new("2", "6421", "3383/3384/3386/3382", $"Chi phí BHXH 17.5%, BHYT 3%, BHTN 1%, KPCĐ 2% DN chịu kỳ {period}", bhxhEr),
        new("3", "3341", "3383/3384/3386", $"Khấu trừ BHXH 8%, BHYT 1.5%, BHTN 1% phần NLĐ kỳ {period}", bhxhEmp),
        new("4", "3341", "3335", $"Khấu trừ thuế TNCN phải nộp NSNN kỳ {period}", pit),
        new("5", "3341", "1121", $"Chi trả thực lĩnh qua lô chuyển khoản ngân hàng kỳ {period}", net)
    ];

    private static List<AuditDiffEntryDto> BuildSeedPayrollAudit(
        string period, int step, decimal variancePct, bool varianceAlert, string lockHash,
        string step1At, string step2By, string step2At, string step3By, string step3At)
    {
        var entries = new List<AuditDiffEntryDto>
        {
            new(
                Id: $"aud-{period}-s1",
                ActionLabel: "Bước 1 · HR lập & trình bảng lương",
                Actor: "Hoàng Lan Hương",
                ActorRole: "HR C&B",
                Timestamp: step1At,
                Note: varianceAlert
                    ? $"Biến động quỹ lương {variancePct:+0.00;-0.00}% vượt ngưỡng cảnh báo 10% (có thưởng quý 4 & OT cuối năm)."
                    : $"Biến động quỹ lương {variancePct:+0.00;-0.00}% trong ngưỡng kiểm soát <= 10%.",
                Before: new Dictionary<string, object?> { ["approvalStep"] = 0, ["status"] = "DRAFT", ["isImmutableLocked"] = false },
                After: new Dictionary<string, object?> { ["approvalStep"] = 1, ["status"] = "STEP1_HR_PREPARED", ["isImmutableLocked"] = false, ["varianceAlert"] = varianceAlert }
            )
        };
        if (step >= 2)
        {
            entries.Insert(0, new AuditDiffEntryDto(
                Id: $"aud-{period}-s2",
                ActionLabel: "Bước 2 · Kế toán trưởng đối chiếu 334/338",
                Actor: step2By,
                ActorRole: "Kế toán trưởng",
                Timestamp: step2At,
                Note: "Đã khớp chứng từ công, BHXH 2024, khấu trừ TNCN và bút toán 334/338.",
                Before: new Dictionary<string, object?> { ["approvalStep"] = 1, ["status"] = "STEP1_HR_PREPARED", ["step2By"] = "" },
                After: new Dictionary<string, object?> { ["approvalStep"] = 2, ["status"] = "STEP2_ACCOUNTANT_APPROVED", ["step2By"] = step2By }
            ));
        }
        if (step >= 3)
        {
            entries.Insert(0, new AuditDiffEntryDto(
                Id: $"aud-{period}-s3",
                ActionLabel: "Bước 3 · Giám đốc khóa cứng SHA-256 bất biến",
                Actor: step3By,
                ActorRole: "Giám đốc",
                Timestamp: step3At,
                Note: "Đã khóa bất biến bảng lương và cấp phép xuất lô chuyển khoản ngân hàng.",
                Before: new Dictionary<string, object?> { ["approvalStep"] = 2, ["status"] = "STEP2_ACCOUNTANT_APPROVED", ["isImmutableLocked"] = false, ["lockHash"] = "" },
                After: new Dictionary<string, object?> { ["approvalStep"] = 3, ["status"] = "STEP3_DIRECTOR_LOCKED", ["isImmutableLocked"] = true, ["lockHash"] = lockHash }
            ));
        }
        return entries;
    }

    private static string MapStepStatus(int step) => step switch
    {
        <= 1 => "STEP1_HR_PREPARED",
        2 => "STEP2_ACCOUNTANT_APPROVED",
        _ => "STEP3_DIRECTOR_LOCKED"
    };

    private static string MapStepLabel(int step) => step switch
    {
        <= 1 => "Bước 1/3 · HR đã lập",
        2 => "Bước 2/3 · KTT đã duyệt",
        _ => "Bước 3/3 · GĐ khóa cứng SHA-256"
    };

    private static string MapEssTypeLabel(string type) => type.ToUpperInvariant() switch
    {
        "LEAVE" => "Đơn nghỉ phép",
        "OT" => "Đăng ký làm thêm giờ (OT)",
        "PIT_CERT_ND70" => "Chứng từ khấu trừ TNCN NĐ 70",
        _ => type
    };

    private static string MapEssStatusLabel(string st) => st.ToUpperInvariant() switch
    {
        "PENDING" => "Chờ duyệt",
        "APPROVED" => "Đã duyệt",
        "REJECTED" => "Từ chối",
        "ISSUED" => "Đã cấp chứng từ",
        _ => st
    };

    public async Task<object> GetSummaryAsync(CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        var stat = await GetStatutoryParamsAsync(ct);
        var ess = await ListEssRequestsAsync(null, null, null, null, ct);
        var locks = await ListPayrollLocksAsync(null, null, ct);
        var pit = await ListPitSettlementsAsync(2026, null, null, ct);

        var latest = locks.OrderByDescending(x => x.Period).FirstOrDefault();
        return new
        {
            statutory = new
            {
                stat.ReferenceSalary,
                stat.BhxhBhytCap,
                stat.EffectiveDate,
                stat.MandatoryContract1MonthPlus,
                stat.MandatoryPartTimeEligible,
                stat.EmpTotalRate,
                stat.ErTotalRate
            },
            ess = new
            {
                totalRequests = ess.Items.Count,
                pendingRequests = ess.Items.Count(x => x.Status == "PENDING"),
                approvedOrIssued = ess.Items.Count(x => x.Status is "APPROVED" or "ISSUED")
            },
            payrollLocks = new
            {
                totalRuns = locks.Count,
                lockedCount = locks.Count(x => x.IsImmutableLocked),
                pendingApprovalCount = locks.Count(x => !x.IsImmutableLocked),
                varianceAlertCount = locks.Count(x => x.VarianceAlert),
                latestPeriod = latest?.Period ?? "2026-12",
                latestGrossTotal = latest?.GrossTotal ?? 0m,
                latestNetTotal = latest?.TotalNetPay ?? 0m
            },
            pit05Qtt = pit.Summary
        };
    }

    public async Task<StatutoryParamsDto> GetStatutoryParamsAsync(CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        return await _pool.ExecuteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """SELECT * FROM "HrStatutoryParams" WHERE "Id" = @id LIMIT 1;""";
            VinaDbUtil.AddParameter(cmd, "@id", "vn-2025-2026");
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new InvalidOperationException("Statutory params seed missing.");
            return ReadStatutoryParams(r);
        }, ct);
    }

    public async Task<StatutoryParamsDto> UpdateStatutoryParamsAsync(UpdateStatutoryParamsDto dto, string actor, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        var current = await GetStatutoryParamsAsync(ct);
        var nowUtc = DateTimeOffset.UtcNow.ToString("O");
        var newCap = dto.ReferenceSalary * dto.BhxhCapMultiplier;

        var auditEntry = new AuditDiffEntryDto(
            Id: $"stat_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            ActionLabel: "Cập nhật tham số Luật BHXH 2024 & Thuế",
            Actor: actor,
            ActorRole: "Quản trị C&B",
            Timestamp: nowUtc,
            Note: string.IsNullOrWhiteSpace(dto.Note) ? "Điều chỉnh tham số định mức BHXH/BHTN/TNCN" : dto.Note.Trim(),
            Before: new Dictionary<string, object?>
            {
                ["referenceSalary"] = current.ReferenceSalary,
                ["bhxhBhytCap"] = current.BhxhBhytCap,
                ["minWageRegion1"] = current.MinWageRegion1,
                ["minWageRegion2"] = current.MinWageRegion2,
                ["minWageRegion3"] = current.MinWageRegion3,
                ["minWageRegion4"] = current.MinWageRegion4,
                ["mandatoryContract1MonthPlus"] = current.MandatoryContract1MonthPlus,
                ["mandatoryPartTimeEligible"] = current.MandatoryPartTimeEligible,
                ["personalDeduction"] = current.PersonalDeduction,
                ["dependentDeduction"] = current.DependentDeduction
            },
            After: new Dictionary<string, object?>
            {
                ["referenceSalary"] = dto.ReferenceSalary,
                ["bhxhBhytCap"] = newCap,
                ["minWageRegion1"] = dto.MinWageRegion1,
                ["minWageRegion2"] = dto.MinWageRegion2,
                ["minWageRegion3"] = dto.MinWageRegion3,
                ["minWageRegion4"] = dto.MinWageRegion4,
                ["mandatoryContract1MonthPlus"] = dto.MandatoryContract1MonthPlus,
                ["mandatoryPartTimeEligible"] = dto.MandatoryPartTimeEligible,
                ["personalDeduction"] = dto.PersonalDeduction,
                ["dependentDeduction"] = dto.DependentDeduction
            }
        );

        var nextAudits = new List<AuditDiffEntryDto> { auditEntry };
        nextAudits.AddRange(current.AuditEntries.Take(19));

        await _pool.ExecuteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE "HrStatutoryParams" SET
                    "EffectiveDate" = @eff,
                    "LegalBasis" = @basis,
                    "ReferenceSalary" = @refSal,
                    "BhxhCapMultiplier" = @mult,
                    "MinWageRegion1" = @r1,
                    "MinWageRegion2" = @r2,
                    "MinWageRegion3" = @r3,
                    "MinWageRegion4" = @r4,
                    "EmpBhxhRate" = @ebhxh,
                    "EmpBhytRate" = @ebhyt,
                    "EmpBhtnRate" = @ebhtn,
                    "ErBhxhRate" = @erbhxh,
                    "ErBhytRate" = @erbhyt,
                    "ErBhtnRate" = @erbhtn,
                    "ErTradeUnionRate" = @ertu,
                    "MandatoryContract1MonthPlus" = @m1m,
                    "MandatoryPartTimeEligible" = @mpt,
                    "MandatoryHouseholdOwner" = @mhh,
                    "PersonalDeduction" = @pd,
                    "DependentDeduction" = @dd,
                    "UpdatedBy" = @uby,
                    "UpdatedAtUtc" = @uat,
                    "AuditHistoryJson" = @audit
                WHERE "Id" = @id;
                """;
            VinaDbUtil.AddParameter(cmd, "@id", "vn-2025-2026");
            VinaDbUtil.AddParameter(cmd, "@eff", string.IsNullOrWhiteSpace(dto.EffectiveDate) ? current.EffectiveDate : dto.EffectiveDate.Trim());
            VinaDbUtil.AddParameter(cmd, "@basis", string.IsNullOrWhiteSpace(dto.LegalBasis) ? current.LegalBasis : dto.LegalBasis.Trim());
            VinaDbUtil.AddParameter(cmd, "@refSal", dto.ReferenceSalary);
            VinaDbUtil.AddParameter(cmd, "@mult", dto.BhxhCapMultiplier);
            VinaDbUtil.AddParameter(cmd, "@r1", dto.MinWageRegion1);
            VinaDbUtil.AddParameter(cmd, "@r2", dto.MinWageRegion2);
            VinaDbUtil.AddParameter(cmd, "@r3", dto.MinWageRegion3);
            VinaDbUtil.AddParameter(cmd, "@r4", dto.MinWageRegion4);
            VinaDbUtil.AddParameter(cmd, "@ebhxh", dto.EmpBhxhRate);
            VinaDbUtil.AddParameter(cmd, "@ebhyt", dto.EmpBhytRate);
            VinaDbUtil.AddParameter(cmd, "@ebhtn", dto.EmpBhtnRate);
            VinaDbUtil.AddParameter(cmd, "@erbhxh", dto.ErBhxhRate);
            VinaDbUtil.AddParameter(cmd, "@erbhyt", dto.ErBhytRate);
            VinaDbUtil.AddParameter(cmd, "@erbhtn", dto.ErBhtnRate);
            VinaDbUtil.AddParameter(cmd, "@ertu", dto.ErTradeUnionRate);
            VinaDbUtil.AddParameter(cmd, "@m1m", dto.MandatoryContract1MonthPlus ? 1 : 0);
            VinaDbUtil.AddParameter(cmd, "@mpt", dto.MandatoryPartTimeEligible ? 1 : 0);
            VinaDbUtil.AddParameter(cmd, "@mhh", dto.MandatoryHouseholdOwner ? 1 : 0);
            VinaDbUtil.AddParameter(cmd, "@pd", dto.PersonalDeduction);
            VinaDbUtil.AddParameter(cmd, "@dd", dto.DependentDeduction);
            VinaDbUtil.AddParameter(cmd, "@uby", actor);
            VinaDbUtil.AddParameter(cmd, "@uat", nowUtc);
            VinaDbUtil.AddParameter(cmd, "@audit", JsonSerializer.Serialize(nextAudits, JsonOpts));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

        return await GetStatutoryParamsAsync(ct);
    }

    public async Task<(string Content, string FileName, string ContentType)> BuildD02LtExportAsync(string period, bool isTsv, CancellationToken ct = default)
    {
        var p = await GetStatutoryParamsAsync(ct);
        var sep = isTsv ? "\t" : ",";
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(sep, new[]
        {
            "STT", "MaNV", "HoVaTen", "SoSoBHXH", "CCCD", "PhongBan", "LoaiHopDong", "VungLuong",
            "MucLuongHopDong", "MucDongBHXH_BHYT", "MucDongBHTN",
            "BHXH_NLD_8pct", "BHYT_NLD_1_5pct", "BHTN_NLD_1pct",
            "BHXH_DN_17_5pct", "BHYT_DN_3pct", "BHTN_DN_1pct", "TongPhaiDong",
            "PhuongAnD02LT", "TuThang", "GhiChuLuatBHXH2024"
        }));

        int stt = 1;
        foreach (var e in Directory)
        {
            var isPartTime = e.ContractType.Contains("Bán thời gian", StringComparison.OrdinalIgnoreCase);
            var eligible = !isPartTime || (p.MandatoryPartTimeEligible && e.BaseSalary >= p.ReferenceSalary);
            if (!eligible) continue;

            var bhxhBase = Math.Min(e.BaseSalary, p.BhxhBhytCap);
            var bhtnCap = e.WageRegion switch
            {
                2 => p.BhtnCapRegion2,
                3 => p.BhtnCapRegion3,
                4 => p.BhtnCapRegion4,
                _ => p.BhtnCapRegion1
            };
            var bhtnBase = Math.Min(e.BaseSalary, bhtnCap);

            var eBhxh = Math.Round(bhxhBase * p.EmpBhxhRate / 100m, 0);
            var eBhyt = Math.Round(bhxhBase * p.EmpBhytRate / 100m, 0);
            var eBhtn = Math.Round(bhtnBase * p.EmpBhtnRate / 100m, 0);
            var erBhxh = Math.Round(bhxhBase * p.ErBhxhRate / 100m, 0);
            var erBhyt = Math.Round(bhxhBase * p.ErBhytRate / 100m, 0);
            var erBhtn = Math.Round(bhtnBase * p.ErBhtnRate / 100m, 0);
            var total = eBhxh + eBhyt + eBhtn + erBhxh + erBhyt + erBhtn;
            var plan = isPartTime ? "TM-BT-41/2024" : (e.BaseSalary > p.BhxhBhytCap ? "DC-TRAN20X" : "TM");
            var note = isPartTime
                ? "Bán thời gian >= Mức tham chiếu (Luật 41/2024/QH15)"
                : (e.BaseSalary > p.BhxhBhytCap ? $"Áp trần 20×{p.ReferenceSalary:N0}={p.BhxhBhytCap:N0}" : "HĐ >= 1 tháng bắt buộc BHXH");

            string Esc(string s) => isTsv ? s.Replace("\t", " ") : $"\"{s.Replace("\"", "\"\"")}\"";
            sb.AppendLine(string.Join(sep, new[]
            {
                stt.ToString(CultureInfo.InvariantCulture),
                Esc(e.Code), Esc(e.FullName), Esc(e.SocialInsNo), Esc(e.Cccd), Esc(e.Department), Esc(e.ContractType),
                $"Vung {e.WageRegion}",
                e.BaseSalary.ToString("F0", CultureInfo.InvariantCulture),
                bhxhBase.ToString("F0", CultureInfo.InvariantCulture),
                bhtnBase.ToString("F0", CultureInfo.InvariantCulture),
                eBhxh.ToString("F0", CultureInfo.InvariantCulture),
                eBhyt.ToString("F0", CultureInfo.InvariantCulture),
                eBhtn.ToString("F0", CultureInfo.InvariantCulture),
                erBhxh.ToString("F0", CultureInfo.InvariantCulture),
                erBhyt.ToString("F0", CultureInfo.InvariantCulture),
                erBhtn.ToString("F0", CultureInfo.InvariantCulture),
                total.ToString("F0", CultureInfo.InvariantCulture),
                Esc(plan), Esc(period), Esc(note)
            }));
            stt++;
        }

        var ext = isTsv ? "tsv" : "csv";
        var ctType = isTsv ? "text/tab-separated-values; charset=utf-8" : "text/csv; charset=utf-8";
        return (sb.ToString(), $"D02-LT-BHXH2024-{period}.{ext}", ctType);
    }

    public async Task<(List<EssRequestDto> Items, object Counts, object Employees)> ListEssRequestsAsync(
        string? employeeCode, string? type, string? status, string? q, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        var items = await _pool.ExecuteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            var ecFilter = string.IsNullOrWhiteSpace(employeeCode) ? "" : employeeCode.Trim();
            var tpFilter = string.IsNullOrWhiteSpace(type) || type.Equals("all", StringComparison.OrdinalIgnoreCase) ? "" : type.Trim();
            var stFilter = string.IsNullOrWhiteSpace(status) || status.Equals("all", StringComparison.OrdinalIgnoreCase) ? "" : status.Trim();
            cmd.CommandText = """
                SELECT * FROM "HrEssRequests"
                WHERE (@ec = '' OR UPPER("EmployeeCode") = UPPER(@ec))
                  AND (@tp = '' OR UPPER("RequestType") = UPPER(@tp))
                  AND (@st = '' OR UPPER("Status") = UPPER(@st))
                ORDER BY "CreatedAtUtc" DESC;
                """;
            VinaDbUtil.AddParameter(cmd, "@ec", ecFilter);
            VinaDbUtil.AddParameter(cmd, "@tp", tpFilter);
            VinaDbUtil.AddParameter(cmd, "@st", stFilter);

            var list = new List<EssRequestDto>();
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var rType = Convert.ToString(r["RequestType"]) ?? "";
                var rStatus = Convert.ToString(r["Status"]) ?? "";
                list.Add(new EssRequestDto(
                    Id: Convert.ToString(r["Id"]) ?? "",
                    RequestCode: Convert.ToString(r["RequestCode"]) ?? "",
                    EmployeeCode: Convert.ToString(r["EmployeeCode"]) ?? "",
                    EmployeeName: Convert.ToString(r["EmployeeName"]) ?? "",
                    Department: Convert.ToString(r["Department"]) ?? "",
                    RequestType: rType,
                    RequestTypeLabel: MapEssTypeLabel(rType),
                    Title: Convert.ToString(r["Title"]) ?? "",
                    FromDate: Convert.ToString(r["FromDate"]) ?? "",
                    ToDate: Convert.ToString(r["ToDate"]) ?? "",
                    Quantity: Convert.ToDecimal(r["Quantity"]),
                    Reason: Convert.ToString(r["Reason"]) ?? "",
                    Status: rStatus,
                    StatusLabel: MapEssStatusLabel(rStatus),
                    ReviewerName: Convert.ToString(r["ReviewerName"]) ?? "",
                    CreatedAtUtc: Convert.ToString(r["CreatedAtUtc"]) ?? ""
                ));
            }
            return list;
        }, ct);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            items = items.Where(x =>
                x.RequestCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.EmployeeCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.EmployeeName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.Reason.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var counts = new
        {
            total = items.Count,
            leave = items.Count(x => x.RequestType == "LEAVE"),
            ot = items.Count(x => x.RequestType == "OT"),
            pitCert = items.Count(x => x.RequestType == "PIT_CERT_ND70"),
            pending = items.Count(x => x.Status == "PENDING")
        };

        var hintMap = Directory.ToDictionary(e => e.Code, e => e, StringComparer.OrdinalIgnoreCase);
        var publicEmployees = await _pool.ExecuteAsync(async conn =>
        {
            var list = new List<object>();
            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = _pool.IsPostgreSql
                    ? """
                        SELECT e."Code", e."FullName",
                               COALESCE(d."Name", 'Nhân sự & Vận hành') AS "DeptName",
                               COALESCE(e."Position", 'Nhân viên') AS "PosName"
                        FROM "Employees" e
                        LEFT JOIN "Departments" d ON e."DepartmentId" = d."Id"
                        WHERE COALESCE(e."IsDeleted", FALSE) = FALSE
                        ORDER BY e."Code";
                        """
                    : """
                        SELECT e."Code", e."FullName",
                               COALESCE(d."Name", 'Nhân sự & Vận hành') AS "DeptName",
                               COALESCE(e."Position", 'Nhân viên') AS "PosName"
                        FROM "Employees" e
                        LEFT JOIN "Departments" d ON e."DepartmentId" = d."Id"
                        WHERE COALESCE(e."IsDeleted", 0) = 0
                        ORDER BY e."Code";
                        """;
                await using var rd = await cmd.ExecuteReaderAsync(ct);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (await rd.ReadAsync(ct))
                {
                    var code = Convert.ToString(rd["Code"]) ?? "";
                    if (string.IsNullOrWhiteSpace(code) || !seen.Add(code)) continue;
                    hintMap.TryGetValue(code, out var dirMatch);
                    list.Add(new
                    {
                        code,
                        fullName = Convert.ToString(rd["FullName"]) ?? dirMatch?.FullName ?? code,
                        department = Convert.ToString(rd["DeptName"]) ?? dirMatch?.Department ?? "Nhân sự & Vận hành",
                        position = Convert.ToString(rd["PosName"]) ?? dirMatch?.Position ?? "Nhân viên",
                        demoPinHint = dirMatch?.DemoPin ?? "123456"
                    });
                }
            }
            catch (Exception ex)
            {
                // Fallback an toàn cho test fixture chỉ dựng bảng HrEssRequests tối giản
                Console.Error.WriteLine($"[MiniHR] ESS public employee lookup fallback: {ex.GetType().Name}: {ex.Message}");
            }
            if (list.Count == 0)
            {
                list.AddRange(Directory.Select(e => (object)new
                {
                    code = e.Code,
                    fullName = e.FullName,
                    department = e.Department,
                    position = e.Position,
                    demoPinHint = e.DemoPin
                }));
            }
            return list;
        }, ct);

        return (items, counts, publicEmployees);
    }

    public async Task<EssRequestDto> CreateEssRequestAsync(CreateEssRequestDto dto, string actor, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        var emp = Directory.FirstOrDefault(e => e.Code.Equals(dto.EmployeeCode.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? new EmployeeDirectoryEntry(dto.EmployeeCode.Trim().ToUpperInvariant(), actor, "Nhân sự", "Nhân viên", "", "", "", "HĐ xác định", 1, 0, 15_000_000m, 1_000_000m, 0m, "Vietcombank", "CN TP.HCM", "0071000099988", "123456", "vc-nd13", "");

        var normType = dto.RequestType.Trim().ToUpperInvariant() switch
        {
            "OT" or "OVERTIME" => "OT",
            "PIT_CERT_ND70" or "PIT_CERT" => "PIT_CERT_ND70",
            _ => "LEAVE"
        };
        var id = $"ess-{Guid.NewGuid():N}"[..16];
        var seq = Random.Shared.Next(100, 999);
        var reqCode = $"ESS-2026-{seq}";
        var fromDate = string.IsNullOrWhiteSpace(dto.FromDate) ? "2026-12-20" : dto.FromDate.Trim();
        var toDate = string.IsNullOrWhiteSpace(dto.ToDate) ? fromDate : dto.ToDate.Trim();
        var qty = dto.Quantity > 0 ? dto.Quantity : 1m;
        var reason = string.IsNullOrWhiteSpace(dto.Reason) ? "Gửi trực tiếp từ Cổng ESS nhân viên" : dto.Reason.Trim();
        var reviewer = normType == "PIT_CERT_ND70" ? "Lê Hoàng Cường (KTT)" : "Nguyễn Văn An (QLTT)";
        var nowUtc = DateTimeOffset.UtcNow.ToString("O");

        await _pool.ExecuteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO "HrEssRequests" (
                    "Id","RequestCode","EmployeeCode","EmployeeName","Department","RequestType",
                    "Title","FromDate","ToDate","Quantity","Reason","Status","ReviewerName","CreatedAtUtc"
                ) VALUES (
                    @id,@code,@ec,@en,@dept,@type,@title,@fd,@td,@qty,@rsn,@st,@rev,@cat
                );
                """;
            VinaDbUtil.AddParameter(cmd, "@id", id);
            VinaDbUtil.AddParameter(cmd, "@code", reqCode);
            VinaDbUtil.AddParameter(cmd, "@ec", emp.Code);
            VinaDbUtil.AddParameter(cmd, "@en", emp.FullName);
            VinaDbUtil.AddParameter(cmd, "@dept", emp.Department);
            VinaDbUtil.AddParameter(cmd, "@type", normType);
            VinaDbUtil.AddParameter(cmd, "@title", dto.Title.Trim());
            VinaDbUtil.AddParameter(cmd, "@fd", fromDate);
            VinaDbUtil.AddParameter(cmd, "@td", toDate);
            VinaDbUtil.AddParameter(cmd, "@qty", qty);
            VinaDbUtil.AddParameter(cmd, "@rsn", reason);
            VinaDbUtil.AddParameter(cmd, "@st", "PENDING");
            VinaDbUtil.AddParameter(cmd, "@rev", reviewer);
            VinaDbUtil.AddParameter(cmd, "@cat", nowUtc);
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

        return new EssRequestDto(id, reqCode, emp.Code, emp.FullName, emp.Department, normType, MapEssTypeLabel(normType),
            dto.Title.Trim(), fromDate, toDate, qty, reason, "PENDING", MapEssStatusLabel("PENDING"), reviewer, nowUtc);
    }

    public async Task<(bool Ok, string? Error, object? Payslip)> UnlockPersonalPayslipAsync(
        Guid orgId, string employeeCode, string pin, string? period, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        var dirMatch = Directory.FirstOrDefault(e => e.Code.Equals(employeeCode, StringComparison.OrdinalIgnoreCase));
        var emp = await LookupEmployeeFromDbAsync(orgId, employeeCode, dirMatch, ct) ?? dirMatch;
        if (emp is null)
            return (false, "Không tìm thấy hồ sơ nhân viên trong danh bạ ESS.", null);

        var candidateHash = ComputePinHash(pin, emp.PinSalt);
        var expectedBytes = Encoding.UTF8.GetBytes(emp.PinHash);
        var actualBytes = Encoding.UTF8.GetBytes(candidateHash);
        if (expectedBytes.Length != actualBytes.Length || !CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes))
            return (false, "Mã PIN cá nhân không chính xác. Truy cập phiếu lương bị từ chối theo NĐ 13/2023/NĐ-CP.", null);

        var p = await GetStatutoryParamsAsync(ct);
        var effPeriod = string.IsNullOrWhiteSpace(period) ? "2026-12" : period.Trim();
        var bhxhBase = Math.Min(emp.BaseSalary, p.BhxhBhytCap);
        var bhtnCap = emp.WageRegion switch { 2 => p.BhtnCapRegion2, 3 => p.BhtnCapRegion3, 4 => p.BhtnCapRegion4, _ => p.BhtnCapRegion1 };
        var bhtnBase = Math.Min(emp.BaseSalary, bhtnCap);

        var bhxhEmp = Math.Round(bhxhBase * p.EmpBhxhRate / 100m, 0);
        var bhytEmp = Math.Round(bhxhBase * p.EmpBhytRate / 100m, 0);
        var bhtnEmp = Math.Round(bhtnBase * p.EmpBhtnRate / 100m, 0);
        var totalInsEmp = bhxhEmp + bhytEmp + bhtnEmp;

        var gross = emp.BaseSalary + emp.Allowances + emp.OvertimePay;
        var mealExempt = 730_000m;
        var depDed = emp.DependentsCount * p.DependentDeduction;
        var taxable = Math.Max(0m, gross - mealExempt - totalInsEmp - p.PersonalDeduction - depDed);
        var pitMonthly = CalculateMonthlyPit(taxable);
        var net = gross - totalInsEmp - pitMonthly;

        static string MaskTail(string s) => s.Length <= 4 ? "****" : new string('*', s.Length - 4) + s[^4..];

        return (true, null, new
        {
            scope = "SELF_ONLY",
            pinVerified = true,
            privacyCompliance = "Nghị định 13/2023/NĐ-CP · Chỉ hiển thị phiếu lương cá nhân của đúng chủ thể xác thực PIN",
            unlockedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
            period = effPeriod,
            employeeCode = emp.Code,
            fullName = emp.FullName,
            department = emp.Department,
            position = emp.Position,
            bankName = emp.BankName,
            maskedBankAccount = MaskTail(emp.BankAccountNo),
            maskedTaxCode = MaskTail(emp.TaxCode),
            baseSalary = emp.BaseSalary,
            allowances = emp.Allowances,
            overtimePay = emp.OvertimePay,
            grossIncome = gross,
            bhxhEmp,
            bhytEmp,
            bhtnEmp,
            totalInsuranceEmp = totalInsEmp,
            personalDeduction = p.PersonalDeduction,
            dependentDeduction = depDed,
            dependentsCount = emp.DependentsCount,
            taxableIncome = taxable,
            pitTax = pitMonthly,
            netSalary = net,
            pitCertHint = $"CT-ND70-2026-{emp.Code}"
        });
    }

    private async Task<EmployeeDirectoryEntry?> LookupEmployeeFromDbAsync(
        Guid orgId, string employeeCode, EmployeeDirectoryEntry? dirMatch, CancellationToken ct)
    {
        return await _pool.ExecuteAsync(async conn =>
        {
            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = _pool.IsPostgreSql
                    ? """
                        SELECT e."Code", e."FullName",
                               COALESCE(d."Name", 'Nhân sự & Vận hành') AS "DeptName",
                               COALESCE(e."Position", 'Nhân viên') AS "PosName",
                               e."TaxCode", e."SocialInsNo", e."WageRegion", e."DependentsCount",
                               e."BaseSalary", e."MealAllowance", e."TransportAllowance",
                               e."PhoneAllowance", e."ResponsibilityAllowance",
                               e."BankName", e."BankAccountNo"
                        FROM "Employees" e
                        LEFT JOIN "Departments" d ON e."DepartmentId" = d."Id"
                        WHERE UPPER(CAST(e."OrgId" AS TEXT)) = @org AND LOWER(e."Code") = LOWER(@code) AND COALESCE(e."IsDeleted", FALSE) = FALSE
                        LIMIT 1;
                        """
                    : """
                        SELECT e."Code", e."FullName",
                               COALESCE(d."Name", 'Nhân sự & Vận hành') AS "DeptName",
                               COALESCE(e."Position", 'Nhân viên') AS "PosName",
                               e."TaxCode", e."SocialInsNo", e."WageRegion", e."DependentsCount",
                               e."BaseSalary", e."MealAllowance", e."TransportAllowance",
                               e."PhoneAllowance", e."ResponsibilityAllowance",
                               e."BankName", e."BankAccountNo"
                        FROM "Employees" e
                        LEFT JOIN "Departments" d ON e."DepartmentId" = d."Id"
                        WHERE UPPER(CAST(e."OrgId" AS TEXT)) = @org AND LOWER(e."Code") = LOWER(@code) AND COALESCE(e."IsDeleted", 0) = 0
                        LIMIT 1;
                        """;
                VinaDbUtil.AddParameter(cmd, "@code", employeeCode.Trim());
                VinaDbUtil.AddParameter(cmd, "@org", orgId.ToString().ToUpperInvariant());
                await using var rd = await cmd.ExecuteReaderAsync(ct);
                if (!await rd.ReadAsync(ct)) return null;

                var code = Convert.ToString(rd["Code"]) ?? employeeCode.Trim();
                var fullName = Convert.ToString(rd["FullName"]) ?? dirMatch?.FullName ?? code;
                var dept = Convert.ToString(rd["DeptName"]) ?? dirMatch?.Department ?? "Nhân sự & Vận hành";
                var pos = Convert.ToString(rd["PosName"]) ?? dirMatch?.Position ?? "Nhân viên";
                var taxCode = rd["TaxCode"] is DBNull ? (dirMatch?.TaxCode ?? "") : (Convert.ToString(rd["TaxCode"]) ?? "");
                var socialInsNo = rd["SocialInsNo"] is DBNull ? (dirMatch?.SocialInsNo ?? "") : (Convert.ToString(rd["SocialInsNo"]) ?? "");
                var wageRegion = rd["WageRegion"] is DBNull ? (dirMatch?.WageRegion ?? 1) : Convert.ToInt32(rd["WageRegion"]);
                var deps = rd["DependentsCount"] is DBNull ? (dirMatch?.DependentsCount ?? 0) : Convert.ToInt32(rd["DependentsCount"]);
                var baseSal = rd["BaseSalary"] is DBNull ? (dirMatch?.BaseSalary ?? 0m) : Convert.ToDecimal(rd["BaseSalary"]);
                decimal DecOrZero(object val) => val is DBNull ? 0m : Convert.ToDecimal(val);
                var allowances = DecOrZero(rd["MealAllowance"]) + DecOrZero(rd["TransportAllowance"])
                    + DecOrZero(rd["PhoneAllowance"]) + DecOrZero(rd["ResponsibilityAllowance"]);
                if (allowances == 0m && dirMatch is not null) allowances = dirMatch.Allowances;
                var bankName = rd["BankName"] is DBNull ? (dirMatch?.BankName ?? "Vietcombank") : (Convert.ToString(rd["BankName"]) ?? "Vietcombank");
                var bankAcct = rd["BankAccountNo"] is DBNull ? (dirMatch?.BankAccountNo ?? "") : (Convert.ToString(rd["BankAccountNo"]) ?? "");

                var demoPin = dirMatch?.DemoPin ?? "123456";
                var salt = dirMatch?.PinSalt ?? $"vc-nd13-{code}";
                var hash = dirMatch?.PinHash ?? ComputePinHash(demoPin, salt);

                return new EmployeeDirectoryEntry(
                    code, fullName, dept, pos, taxCode,
                    dirMatch?.Cccd ?? "", socialInsNo, dirMatch?.ContractType ?? "HĐ lao động",
                    wageRegion > 0 ? wageRegion : 1, Math.Max(0, deps),
                    baseSal, allowances, dirMatch?.OvertimePay ?? 0m,
                    bankName, dirMatch?.BankBranch ?? "", bankAcct,
                    demoPin, salt, hash);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[MiniHR] ESS payslip employee DB lookup fallback: {ex.GetType().Name}: {ex.Message}");
                return null;
            }
        }, ct);
    }

    private static decimal CalculateMonthlyPit(decimal taxable)
    {
        var tiers = new (decimal Low, decimal High, decimal Rate)[]
        {
            (0m, 5_000_000m, 0.05m),
            (5_000_000m, 10_000_000m, 0.10m),
            (10_000_000m, 18_000_000m, 0.15m),
            (18_000_000m, 32_000_000m, 0.20m),
            (32_000_000m, 52_000_000m, 0.25m),
            (52_000_000m, 80_000_000m, 0.30m),
            (80_000_000m, decimal.MaxValue, 0.35m)
        };
        decimal tax = 0m;
        foreach (var t in tiers)
        {
            if (taxable <= t.Low) break;
            tax += Math.Round((Math.Min(taxable, t.High) - t.Low) * t.Rate, 0);
        }
        return tax;
    }

    public async Task<List<PayrollLockDto>> ListPayrollLocksAsync(string? status, string? q, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        var items = await _pool.ExecuteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """SELECT * FROM "HrPayrollApprovalLocks" ORDER BY "Period" DESC;""";
            var list = new List<PayrollLockDto>();
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                list.Add(ReadPayrollLock(r));
            return list;
        }, ct);

        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            if (status.Equals("ALERT", StringComparison.OrdinalIgnoreCase))
                items = items.Where(x => x.VarianceAlert).ToList();
            else if (status.Equals("LOCKED", StringComparison.OrdinalIgnoreCase))
                items = items.Where(x => x.IsImmutableLocked).ToList();
            else if (status.Equals("PENDING", StringComparison.OrdinalIgnoreCase))
                items = items.Where(x => !x.IsImmutableLocked).ToList();
            else
                items = items.Where(x => x.Status.Equals(status, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            items = items.Where(x =>
                x.Period.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.LockHash.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return items;
    }

    public async Task<(int StatusCode, string? Error, PayrollLockDto? Updated, AuditDiffEntryDto? LatestDiff)> AdvancePayrollLockStepAsync(
        string id, string actor, string? note, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        var locks = await ListPayrollLocksAsync(null, null, ct);
        var current = locks.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (current is null)
            return (StatusCodes.Status404NotFound, "Không tìm thấy kỳ bảng lương.", null, null);

        if (current.IsImmutableLocked || current.ApprovalStep >= 3)
            return (StatusCodes.Status409Conflict, "Bảng lương đã khóa cứng SHA-256 ở Bước 3 (Giám đốc), không thể thay đổi hoặc phê duyệt lại.", null, null);

        var nextStep = Math.Min(3, current.ApprovalStep + 1);
        var nextStatus = MapStepStatus(nextStep);
        var nextLocked = nextStep >= 3;
        var nowUtc = DateTimeOffset.UtcNow.ToString("O");

        var step2By = current.Step2By;
        var step2At = current.Step2AtUtc;
        var step3By = current.Step3By;
        var step3At = current.Step3AtUtc;
        var lockHash = current.LockHash;
        string actionLabel;
        string actorRole;

        if (nextStep == 2)
        {
            step2By = actor;
            step2At = nowUtc;
            actionLabel = "Bước 2 · Kế toán trưởng phê duyệt & khớp bút toán 334/338";
            actorRole = "Kế toán trưởng";
        }
        else
        {
            step3By = actor;
            step3At = nowUtc;
            lockHash = ComputeSha256Hex($"{current.Id}|{current.Period}|{current.GrossTotal:F0}|{current.TotalNetPay:F0}|{current.TotalBhxhEmp:F0}|{current.TotalPitTax:F0}|{step3By}|{step3At}");
            actionLabel = "Bước 3 · Giám đốc khóa cứng SHA-256 bất biến";
            actorRole = "Giám đốc";
        }

        var auditEntry = new AuditDiffEntryDto(
            Id: $"aud-{current.Period}-s{nextStep}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            ActionLabel: actionLabel,
            Actor: actor,
            ActorRole: actorRole,
            Timestamp: nowUtc,
            Note: string.IsNullOrWhiteSpace(note)
                ? (nextLocked ? "Khóa cứng bảng lương bất biến, cho phép xuất lô ngân hàng." : "Đã đối chiếu công, BHXH 2024, thuế TNCN & hạch toán 334/338.")
                : note.Trim(),
            Before: new Dictionary<string, object?>
            {
                ["approvalStep"] = current.ApprovalStep,
                ["status"] = current.Status,
                ["isImmutableLocked"] = current.IsImmutableLocked,
                ["lockHash"] = current.LockHash,
                ["step2By"] = current.Step2By,
                ["step3By"] = current.Step3By
            },
            After: new Dictionary<string, object?>
            {
                ["approvalStep"] = nextStep,
                ["status"] = nextStatus,
                ["isImmutableLocked"] = nextLocked,
                ["lockHash"] = lockHash,
                ["step2By"] = step2By,
                ["step3By"] = step3By
            }
        );

        var nextAudits = new List<AuditDiffEntryDto> { auditEntry };
        nextAudits.AddRange(current.AuditEntries);

        await _pool.ExecuteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE "HrPayrollApprovalLocks" SET
                    "ApprovalStep" = @step,
                    "Status" = @st,
                    "IsImmutableLocked" = @lk,
                    "LockHash" = @lh,
                    "Step2By" = @s2b,
                    "Step2AtUtc" = @s2a,
                    "Step3By" = @s3b,
                    "Step3AtUtc" = @s3a,
                    "AuditHistoryJson" = @aj
                WHERE "Id" = @id;
                """;
            VinaDbUtil.AddParameter(cmd, "@id", current.Id);
            VinaDbUtil.AddParameter(cmd, "@step", nextStep);
            VinaDbUtil.AddParameter(cmd, "@st", nextStatus);
            VinaDbUtil.AddParameter(cmd, "@lk", nextLocked ? 1 : 0);
            VinaDbUtil.AddParameter(cmd, "@lh", lockHash);
            VinaDbUtil.AddParameter(cmd, "@s2b", step2By);
            VinaDbUtil.AddParameter(cmd, "@s2a", step2At);
            VinaDbUtil.AddParameter(cmd, "@s3b", step3By);
            VinaDbUtil.AddParameter(cmd, "@s3a", step3At);
            VinaDbUtil.AddParameter(cmd, "@aj", JsonSerializer.Serialize(nextAudits, JsonOpts));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

        var updated = (await ListPayrollLocksAsync(null, null, ct)).First(x => x.Id == current.Id);
        return (StatusCodes.Status200OK, null, updated, auditEntry);
    }

    public async Task<(string Csv, string FileName, string LockHash)?> BuildBankBatchExportAsync(string id, string bankCode, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        var run = (await ListPayrollLocksAsync(null, null, ct)).FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (run is null) return null;

        var p = await GetStatutoryParamsAsync(ct);
        var sb = new StringBuilder();
        var header = bankCode switch
        {
            "VCB" => "STT,SoTaiKhoanHuong,TenNguoiHuong,SoTienVND,NoiDungChuyenKhoan,MaNganHangHuong,ChiNhanh,MaKyLuong,MaKhoaSHA256",
            "TCB" => "SeqNo,BeneficiaryAccount,BeneficiaryName,Amount,Currency,Narrative,BankName,PayrollPeriod,Sha256Lock",
            "BIDV" => "STT,TK_ThuHuong,Ten_ThuHuong,So_Tien,Dien_Giai_Chi_Luong,Ngan_Hang,Chi_Nhanh,Ky_Luong,Hash_Khoa",
            _ => "STT,AccountNo,FullName,TransferAmount,Remark,BankCode,Branch,Period,ImmutableHash"
        };
        sb.AppendLine(header);

        int stt = 1;
        foreach (var emp in Directory)
        {
            var bhxhBase = Math.Min(emp.BaseSalary, p.BhxhBhytCap);
            var ins = Math.Round(bhxhBase * (p.EmpBhxhRate + p.EmpBhytRate + p.EmpBhtnRate) / 100m, 0);
            var gross = emp.BaseSalary + emp.Allowances + emp.OvertimePay;
            var taxable = Math.Max(0m, gross - 730_000m - ins - p.PersonalDeduction - emp.DependentsCount * p.DependentDeduction);
            var pit = CalculateMonthlyPit(taxable);
            var net = gross - ins - pit;
            var narrative = $"CHI LUONG THANG {run.Period} {emp.Code} {emp.FullName}";
            var hashShort = string.IsNullOrWhiteSpace(run.LockHash) ? "DRAFT-NOT-LOCKED" : run.LockHash[..16];

            if (bankCode == "TCB")
            {
                sb.AppendLine($"{stt},\"{emp.BankAccountNo}\",\"{emp.FullName}\",{net:F0},VND,\"{narrative}\",\"{emp.BankName}\",\"{run.Period}\",\"{hashShort}\"");
            }
            else
            {
                sb.AppendLine($"{stt},\"{emp.BankAccountNo}\",\"{emp.FullName}\",{net:F0},\"{narrative}\",\"{emp.BankName}\",\"{emp.BankBranch}\",\"{run.Period}\",\"{hashShort}\"");
            }
            stt++;
        }

        return (sb.ToString(), $"LoLuong-{run.Period}-{bankCode}.csv", run.LockHash);
    }

    public async Task<(List<PitSettlementDto> Items, object Summary)> ListPitSettlementsAsync(int year, string? status, string? q, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        var items = await _pool.ExecuteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """SELECT * FROM "HrPitSettlement05Qtt" WHERE "TaxYear" = @yr ORDER BY "EmployeeCode" ASC;""";
            VinaDbUtil.AddParameter(cmd, "@yr", year);
            var list = new List<PitSettlementDto>();
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                list.Add(ReadPitSettlement(r));
            return list;
        }, ct);

        var allForYear = items;
        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            items = items.Where(x => x.CertStatus.Equals(status, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            items = items.Where(x =>
                x.EmployeeCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.FullName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.TaxCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.CertSerial.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var summary = new
        {
            taxYear = year,
            totalRecords = allForYear.Count,
            issuedCertCount = allForYear.Count(x => x.CertStatus == "ISSUED"),
            pendingCertCount = allForYear.Count(x => x.CertStatus != "ISSUED"),
            totalAnnualGross = allForYear.Sum(x => x.AnnualGrossIncome),
            totalAnnualTaxable = allForYear.Sum(x => x.AnnualTaxableIncome),
            totalAnnualPitPayable = allForYear.Sum(x => x.AnnualPitPayable),
            totalAnnualPitWithheld = allForYear.Sum(x => x.AnnualPitWithheld),
            totalPitDifference = allForYear.Sum(x => x.PitDifference)
        };

        return (items, summary);
    }

    public async Task<object> BatchIssuePitCertsAsync(List<string>? ids, int taxYear, string? symbol, string actor, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        var (all, _) = await ListPitSettlementsAsync(taxYear, null, null, ct);
        var targetIds = ids is { Count: > 0 }
            ? new HashSet<string>(ids.Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase)
            : all.Where(x => x.CertStatus != "ISSUED").Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var nextSeq = all.Count(x => x.CertStatus == "ISSUED") + 1;
        var certSymbol = string.IsNullOrWhiteSpace(symbol) ? "1C26TVC" : symbol.Trim().ToUpperInvariant();
        var nowUtc = DateTimeOffset.UtcNow.ToString("O");
        var issued = new List<PitSettlementDto>();
        int skipped = 0;

        await _pool.ExecuteAsync(async conn =>
        {
            foreach (var row in all.Where(x => targetIds.Contains(x.Id)))
            {
                if (row.CertStatus == "ISSUED")
                {
                    skipped++;
                    continue;
                }
                var serial = $"CT-ND70-{taxYear}-{nextSeq++:000000}";
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    UPDATE "HrPitSettlement05Qtt" SET
                        "CertStatus" = @st,
                        "CertSerial" = @ser,
                        "CertSymbol" = @sym,
                        "CertIssuedAtUtc" = @iat
                    WHERE "Id" = @id;
                    """;
                VinaDbUtil.AddParameter(cmd, "@id", row.Id);
                VinaDbUtil.AddParameter(cmd, "@st", "ISSUED");
                VinaDbUtil.AddParameter(cmd, "@ser", serial);
                VinaDbUtil.AddParameter(cmd, "@sym", certSymbol);
                VinaDbUtil.AddParameter(cmd, "@iat", nowUtc);
                await cmd.ExecuteNonQueryAsync(ct);

                issued.Add(row with { CertStatus = "ISSUED", CertSerial = serial, CertSymbol = certSymbol, CertIssuedAtUtc = nowUtc });
            }
        }, ct);

        return new
        {
            issuedBy = actor,
            issuedAtUtc = nowUtc,
            legalBasis = "Nghị định 70/2025/NĐ-CP · Chứng từ khấu trừ thuế TNCN điện tử",
            issuedCount = issued.Count,
            skippedCount = skipped,
            items = issued
        };
    }

    private static StatutoryParamsDto ReadStatutoryParams(DbDataReader r)
    {
        var refSal = Convert.ToDecimal(r["ReferenceSalary"]);
        var mult = Convert.ToInt32(r["BhxhCapMultiplier"]);
        var r1 = Convert.ToDecimal(r["MinWageRegion1"]);
        var r2 = Convert.ToDecimal(r["MinWageRegion2"]);
        var r3 = Convert.ToDecimal(r["MinWageRegion3"]);
        var r4 = Convert.ToDecimal(r["MinWageRegion4"]);
        var eBhxh = Convert.ToDecimal(r["EmpBhxhRate"]);
        var eBhyt = Convert.ToDecimal(r["EmpBhytRate"]);
        var eBhtn = Convert.ToDecimal(r["EmpBhtnRate"]);
        var erBhxh = Convert.ToDecimal(r["ErBhxhRate"]);
        var erBhyt = Convert.ToDecimal(r["ErBhytRate"]);
        var erBhtn = Convert.ToDecimal(r["ErBhtnRate"]);
        var erTu = Convert.ToDecimal(r["ErTradeUnionRate"]);
        var audits = DeserializeList<AuditDiffEntryDto>(Convert.ToString(r["AuditHistoryJson"]));

        return new StatutoryParamsDto(
            Id: Convert.ToString(r["Id"]) ?? "vn-2025-2026",
            EffectiveDate: Convert.ToString(r["EffectiveDate"]) ?? "2025-07-01",
            LegalBasis: Convert.ToString(r["LegalBasis"]) ?? "",
            ReferenceSalary: refSal,
            BhxhCapMultiplier: mult,
            BhxhBhytCap: refSal * mult,
            MinWageRegion1: r1,
            MinWageRegion2: r2,
            MinWageRegion3: r3,
            MinWageRegion4: r4,
            BhtnCapRegion1: r1 * 20m,
            BhtnCapRegion2: r2 * 20m,
            BhtnCapRegion3: r3 * 20m,
            BhtnCapRegion4: r4 * 20m,
            EmpBhxhRate: eBhxh,
            EmpBhytRate: eBhyt,
            EmpBhtnRate: eBhtn,
            EmpTotalRate: eBhxh + eBhyt + eBhtn,
            ErBhxhRate: erBhxh,
            ErBhytRate: erBhyt,
            ErBhtnRate: erBhtn,
            ErTradeUnionRate: erTu,
            ErTotalRate: erBhxh + erBhyt + erBhtn + erTu,
            MandatoryContract1MonthPlus: Convert.ToInt32(r["MandatoryContract1MonthPlus"]) != 0,
            MandatoryPartTimeEligible: Convert.ToInt32(r["MandatoryPartTimeEligible"]) != 0,
            MandatoryHouseholdOwner: Convert.ToInt32(r["MandatoryHouseholdOwner"]) != 0,
            PersonalDeduction: Convert.ToDecimal(r["PersonalDeduction"]),
            DependentDeduction: Convert.ToDecimal(r["DependentDeduction"]),
            UpdatedBy: Convert.ToString(r["UpdatedBy"]) ?? "",
            UpdatedAtUtc: Convert.ToString(r["UpdatedAtUtc"]) ?? "",
            AuditEntries: audits
        );
    }

    private static PayrollLockDto ReadPayrollLock(DbDataReader r)
    {
        var step = Convert.ToInt32(r["ApprovalStep"]);
        return new PayrollLockDto(
            Id: Convert.ToString(r["Id"]) ?? "",
            Period: Convert.ToString(r["Period"]) ?? "",
            Title: Convert.ToString(r["Title"]) ?? "",
            EmployeeCount: Convert.ToInt32(r["EmployeeCount"]),
            PrevGrossTotal: Convert.ToDecimal(r["PrevGrossTotal"]),
            GrossTotal: Convert.ToDecimal(r["GrossTotal"]),
            VariancePct: Convert.ToDecimal(r["VariancePct"]),
            VarianceAlert: Convert.ToInt32(r["VarianceAlert"]) != 0,
            TotalBhxhEmp: Convert.ToDecimal(r["TotalBhxhEmp"]),
            TotalBhxhEr: Convert.ToDecimal(r["TotalBhxhEr"]),
            TotalPitTax: Convert.ToDecimal(r["TotalPitTax"]),
            TotalNetPay: Convert.ToDecimal(r["TotalNetPay"]),
            ApprovalStep: step,
            Status: Convert.ToString(r["Status"]) ?? MapStepStatus(step),
            StatusLabel: MapStepLabel(step),
            IsImmutableLocked: Convert.ToInt32(r["IsImmutableLocked"]) != 0,
            LockHash: Convert.ToString(r["LockHash"]) ?? "",
            Step1By: Convert.ToString(r["Step1By"]) ?? "",
            Step1AtUtc: Convert.ToString(r["Step1AtUtc"]) ?? "",
            Step2By: Convert.ToString(r["Step2By"]) ?? "",
            Step2AtUtc: Convert.ToString(r["Step2AtUtc"]) ?? "",
            Step3By: Convert.ToString(r["Step3By"]) ?? "",
            Step3AtUtc: Convert.ToString(r["Step3AtUtc"]) ?? "",
            AccountingJournal: DeserializeList<JournalLineDto>(Convert.ToString(r["AccountingJournalJson"])),
            AuditEntries: DeserializeList<AuditDiffEntryDto>(Convert.ToString(r["AuditHistoryJson"]))
        );
    }

    private static PitSettlementDto ReadPitSettlement(DbDataReader r) => new(
        Id: Convert.ToString(r["Id"]) ?? "",
        TaxYear: Convert.ToInt32(r["TaxYear"]),
        EmployeeCode: Convert.ToString(r["EmployeeCode"]) ?? "",
        FullName: Convert.ToString(r["FullName"]) ?? "",
        TaxCode: Convert.ToString(r["TaxCode"]) ?? "",
        Cccd: Convert.ToString(r["Cccd"]) ?? "",
        Department: Convert.ToString(r["Department"]) ?? "",
        DependentsCount: Convert.ToInt32(r["DependentsCount"]),
        AnnualGrossIncome: Convert.ToDecimal(r["AnnualGrossIncome"]),
        AnnualInsuranceDeduction: Convert.ToDecimal(r["AnnualInsuranceDeduction"]),
        PersonalDeductionAnnual: Convert.ToDecimal(r["PersonalDeductionAnnual"]),
        DependentDeductionAnnual: Convert.ToDecimal(r["DependentDeductionAnnual"]),
        AnnualTaxableIncome: Convert.ToDecimal(r["AnnualTaxableIncome"]),
        HighestBracket: Convert.ToInt32(r["HighestBracket"]),
        AnnualPitPayable: Convert.ToDecimal(r["AnnualPitPayable"]),
        AnnualPitWithheld: Convert.ToDecimal(r["AnnualPitWithheld"]),
        PitDifference: Convert.ToDecimal(r["PitDifference"]),
        AuthorizeSettlement: Convert.ToInt32(r["AuthorizeSettlement"]) != 0,
        CertStatus: Convert.ToString(r["CertStatus"]) ?? "PENDING",
        CertSerial: Convert.ToString(r["CertSerial"]) ?? "",
        CertSymbol: Convert.ToString(r["CertSymbol"]) ?? "1C26TVC",
        CertIssuedAtUtc: Convert.ToString(r["CertIssuedAtUtc"]) ?? "",
        Brackets: DeserializeList<PitBracketDetailDto>(Convert.ToString(r["BracketBreakdownJson"]))
    );

    private static List<T> DeserializeList<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<T>>(json, JsonOpts) ?? []; }
        catch { return []; }
    }

    public ValueTask DisposeAsync()
    {
        _initGate.Dispose();
        return _pool.DisposeAsync();
    }
}
