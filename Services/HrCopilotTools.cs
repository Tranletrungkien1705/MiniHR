using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MiniHR.Data;
using MiniHR.Models;
using VinaCore.Core;
using VinaCore.Core.Copilot;

namespace MiniHR.Services;

public static partial class HrCopilotPlatformExtensions
{
    public static IServiceCollection AddMiniHrVinaPlatform(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<IVinaCopilotTool, CheckEmployeeLeaveBalanceTool>();
        services.AddSingleton<IVinaCopilotTool, CalculateVn2026PayrollPreviewTool>();
        services.AddSingleton<IVinaCopilotTool, CreateLeaveRequestDraftTool>();
        services.AddSingleton<IVinaCopilotTool, ListActiveCandidatesAndInterviewsTool>();

        services.AddVinaCorePlatform(opts =>
        {
            opts.ConnectionString = connectionString;
            opts.SystemCode = "MiniHR";
            opts.Persona = new VinaCopilotPersona(
                BotName: "HrCopilot",
                SystemCode: "MiniHR",
                RoleTitle: "Trợ lý Nhân sự & Tiền lương (C&B · Tuyển dụng · Nhân viên · Admin)",
                WelcomeMessage: "Xin chào! Tôi là HrCopilot của MiniHR. Tôi có thể kiểm tra số phép năm, giả lập bảng lương NET/GROSS & BHXH/TNCN 2026, lập đơn xin nghỉ phép (có Thẻ Xác Nhận trước khi ghi DB) và tra cứu ứng viên ATS.",
                SuggestedPrompts:
                [
                    "Kiểm tra phép năm của nhân viên NV0002",
                    "Tính thử lương NET/GROSS mức lương 25 triệu 1 người phụ thuộc",
                    "Tạo đơn xin nghỉ phép năm cho NV0002 ngày mai lý do việc gia đình",
                    "Danh sách ứng viên và lịch phỏng vấn đang mở"
                ],
                SystemInstruction: "Ưu tiên gọi các công cụ tra cứu quỹ phép năm, giả lập lương NET/GROSS VN 2026, lập nháp đơn nghỉ phép (bắt buộc Confirm Card) và danh sách ứng viên/phỏng vấn ATS.");
            opts.ResolveActor = ResolveActor;
        });

        return services;
    }

    public static CopilotActorContext ResolveActor(HttpContext http)
    {
        var user = http.User;
        if (user.Identity?.IsAuthenticated == true)
        {
            var uid = user.FindFirstValue("sub")
                ?? user.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? user.FindFirstValue("email")
                ?? user.Identity.Name
                ?? "authenticated-hr-user";
            var email = user.FindFirstValue("email") ?? user.FindFirstValue(ClaimTypes.Email);
            var fullName = user.FindFirstValue("name") ?? user.FindFirstValue(ClaimTypes.Name) ?? email ?? uid;
            var roles = user.FindAll(ClaimTypes.Role)
                .Concat(user.FindAll("role"))
                .Concat(user.FindAll("roles"))
                .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (roles.Count == 0) roles.Add("Nhân viên");

            return new CopilotActorContext(
                UserId: uid,
                Email: email,
                FullName: fullName,
                Roles: roles,
                TenantId: user.FindFirstValue("tenant_id"),
                IpAddress: http.Connection.RemoteIpAddress?.ToString());
        }

        // MiniHR is an internal HR workspace without a mandatory login gate;
        // unauthenticated workspace requests receive standard operational roles (non-Admin).
        return new CopilotActorContext(
            UserId: "hr-workspace",
            Email: "huong.hl@vinacore.vn",
            FullName: "Chuyên viên HR & C&B",
            Roles: ["C&B", "Tuyển dụng", "Nhân viên"],
            IpAddress: http.Connection.RemoteIpAddress?.ToString());
    }
}

internal static partial class HrCopilotHelper
{
    public static (IServiceScope Scope, Guid OrgId) CreateTenantScope(
        IServiceScopeFactory scopeFactory,
        IHttpContextAccessor? httpAccessor,
        CopilotActorContext actor)
    {
        var scope = scopeFactory.CreateScope();
        var httpTenant = httpAccessor?.HttpContext?.RequestServices.GetService<ITenantContext>();
        var scopedTenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        if (httpTenant is not null && httpTenant.OrgId != Guid.Empty)
        {
            scopedTenant.OrgId = httpTenant.OrgId;
        }
        else if (Guid.TryParse(actor.TenantId, out var tid) && tid != Guid.Empty)
        {
            scopedTenant.OrgId = tid;
        }
        return (scope, scopedTenant.OrgId);
    }

    public static string? GetArg(IReadOnlyDictionary<string, object?> args, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (args.TryGetValue(k, out var val) && val is not null)
            {
                var s = val.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(s)) return s;
            }
        }
        return null;
    }

    public static decimal? GetDecimalArg(IReadOnlyDictionary<string, object?> args, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (args.TryGetValue(k, out var val) && val is not null &&
                decimal.TryParse(val.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var d))
            {
                return d;
            }
        }
        return null;
    }

    public static int? GetIntArg(IReadOnlyDictionary<string, object?> args, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (args.TryGetValue(k, out var val) && val is not null && int.TryParse(val.ToString(), out var n))
            {
                return n;
            }
        }
        return null;
    }

    public static string? ExtractEmployeeCode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = EmpCodeRegex().Match(text);
        return m.Success ? m.Value.ToUpperInvariant() : null;
    }

    [GeneratedRegex(@"\bNV\d{3,6}\b", RegexOptions.IgnoreCase)]
    private static partial Regex EmpCodeRegex();
}

public sealed class CheckEmployeeLeaveBalanceTool(IServiceScopeFactory scopeFactory, IHttpContextAccessor? httpAccessor = null) : IVinaCopilotTool
{
    public string Name => "check_employee_leave_balance";
    public string DisplayName => "Kiểm tra quỹ phép năm nhân viên";
    public string Description => "Tra cứu số ngày phép năm còn lại, phép đã nghỉ và đơn nghỉ phép đang chờ duyệt của nhân viên.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Nhân viên", "C&B", "Tuyển dụng", "HR", "Admin", "Manager"];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "kiem tra phep", "tra cuu phep", "phep nam", "quy phep", "so phep con",
        "ngay phep con", "leave balance", "bao nhieu phep"
    ];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("employeeCode", "string", "Mã nhân viên (vd: NV0002)", false),
        new("employeeName", "string", "Họ tên nhân viên", false),
        new("query", "string", "Nội dung câu hỏi gốc", false)
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        var (scope, _) = HrCopilotHelper.CreateTenantScope(scopeFactory, httpAccessor, actor);
        using (scope)
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var queryText = HrCopilotHelper.GetArg(arguments, "query") ?? string.Empty;
            var codeFilter = HrCopilotHelper.GetArg(arguments, "employeeCode", "code")
                ?? HrCopilotHelper.ExtractEmployeeCode(queryText);
            var nameFilter = HrCopilotHelper.GetArg(arguments, "employeeName", "customerName");

            var employees = await db.Employees.AsNoTracking()
                .Include(e => e.Department)
                .Include(e => e.Leaves)
                .Where(e => !e.IsDeleted)
                .OrderBy(e => e.Code)
                .ToListAsync(ct);

            List<Employee> matched = employees;
            if (!string.IsNullOrWhiteSpace(codeFilter))
            {
                matched = employees.Where(e => e.Code.Equals(codeFilter, StringComparison.OrdinalIgnoreCase)).ToList();
            }
            else if (!string.IsNullOrWhiteSpace(nameFilter))
            {
                var nf = VinaVietnameseIntentRouter.Normalize(nameFilter);
                matched = employees.Where(e => VinaVietnameseIntentRouter.Normalize(e.FullName).Contains(nf)).ToList();
            }
            else if (!string.IsNullOrWhiteSpace(queryText))
            {
                var nq = VinaVietnameseIntentRouter.Normalize(queryText);
                var byName = employees.Where(e => nq.Contains(VinaVietnameseIntentRouter.Normalize(e.FullName))).ToList();
                if (byName.Count > 0) matched = byName;
            }

            var display = matched.Take(10).ToList();
            var rows = display.Select(e =>
            {
                var balance = e.LeaveBalanceDays > 0m ? e.LeaveBalanceDays : e.AnnualLeaveDays;
                var pending = e.Leaves.Count(l => l.Status is LeaveStatus.Pending or LeaveStatus.PendingL2);
                var approvedAnnual = e.Leaves
                    .Where(l => l.Status == LeaveStatus.Approved && l.Type == LeaveType.Annual)
                    .Sum(l => l.EffectiveDays > 0m ? l.EffectiveDays : l.Days);

                return (IReadOnlyList<string>)
                [
                    e.Code,
                    e.FullName,
                    e.Department?.Name ?? "—",
                    $"{e.AnnualLeaveDays} ngày",
                    $"{balance:0.#} ngày",
                    $"{approvedAnnual:0.#} đã nghỉ · {pending} chờ duyệt"
                ];
            }).ToList();

            string summary;
            if (display.Count == 0)
            {
                summary = $"Không tìm thấy nhân viên khớp với '{codeFilter ?? nameFilter ?? queryText}'.";
            }
            else if (display.Count == 1)
            {
                var e = display[0];
                var balance = e.LeaveBalanceDays > 0m ? e.LeaveBalanceDays : e.AnnualLeaveDays;
                var pending = e.Leaves.Count(l => l.Status is LeaveStatus.Pending or LeaveStatus.PendingL2);
                summary = $"Nhân viên {e.Code} ({e.FullName} · {e.Department?.Name ?? "—"}) hiện còn {balance:0.#} ngày phép năm (chỉ tiêu {e.AnnualLeaveDays} ngày, đang có {pending} đơn chờ duyệt).";
            }
            else
            {
                var totalAvail = display.Sum(e => e.LeaveBalanceDays > 0m ? e.LeaveBalanceDays : e.AnnualLeaveDays);
                summary = $"Hiển thị quỹ phép năm của {display.Count}/{employees.Count} nhân viên đang hoạt động (tổng phép tồn nhóm hiển thị: {totalAvail:0.#} ngày).";
            }

            return new CopilotToolResult(
                Summary: summary,
                Table: new CopilotTableData("Quỹ phép năm nhân viên", ["Mã NV", "Họ tên", "Phòng ban", "Phép chuẩn", "Còn lại", "Tình hình nghỉ"], rows),
                ExportLinks:
                [
                    new CopilotExportLink("Xuất Excel HR (.xlsx)", "xlsx", "/api/v1/export/hr.xlsx"),
                    new CopilotExportLink("In PDF Báo cáo HR", "pdf", "/api/v1/export/hr.pdf")
                ]);
        }
    }
}

public sealed partial class CalculateVn2026PayrollPreviewTool(IServiceScopeFactory scopeFactory, IHttpContextAccessor? httpAccessor = null) : IVinaCopilotTool
{
    public string Name => "calculate_vn_2026_payroll_preview";
    public string DisplayName => "Tính thử lương NET/GROSS & BHXH/TNCN 2026";
    public string Description => "Giả lập bảng lương chuẩn Việt Nam 2026: tính BHXH/BHYT/BHTN (trần 46.8M), giảm trừ gia cảnh 11M + 4.4M/NPT, thuế TNCN 7 bậc, thực nhận NET và chi phí NSDLĐ 23.5%.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["C&B", "HR", "Admin", "Manager"];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "tinh thu luong", "tinh luong", "luong net", "luong gross", "thue tncn",
        "bhxh", "payroll", "pit", "thuc nhan", "gia lap luong", "muc luong"
    ];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("baseSalary", "number", "Lương cơ bản / Gross (VNĐ)", false),
        new("dependents", "integer", "Số người phụ thuộc", false),
        new("wageRegion", "integer", "Vùng lương tối thiểu (1-4)", false),
        new("otHours150", "number", "Giờ OT 150%", false),
        new("mealAllowance", "number", "Phụ cấp ăn ca (VNĐ)", false),
        new("employeeCode", "string", "Mã nhân viên nếu tính từ hồ sơ", false),
        new("query", "string", "Nội dung câu hỏi gốc", false)
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        var (scope, _) = HrCopilotHelper.CreateTenantScope(scopeFactory, httpAccessor, actor);
        using (scope)
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var queryText = HrCopilotHelper.GetArg(arguments, "query") ?? string.Empty;
            var norm = VinaVietnameseIntentRouter.Normalize(queryText);

            var empCode = HrCopilotHelper.GetArg(arguments, "employeeCode", "code")
                ?? HrCopilotHelper.ExtractEmployeeCode(queryText);

            Employee? emp = null;
            if (!string.IsNullOrWhiteSpace(empCode))
            {
                emp = await db.Employees.AsNoTracking()
                    .FirstOrDefaultAsync(e => !e.IsDeleted && e.Code == empCode, ct);
            }

            var explicitSalary = HrCopilotHelper.GetDecimalArg(arguments, "baseSalary", "salary");
            if (!explicitSalary.HasValue)
            {
                var trMatch = MillionRegex().Match(norm);
                if (trMatch.Success && decimal.TryParse(trMatch.Groups[1].Value.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var mVal))
                {
                    explicitSalary = mVal * 1_000_000m;
                }
                else
                {
                    var rawMatch = RawVndRegex().Match(queryText);
                    if (rawMatch.Success && decimal.TryParse(rawMatch.Value.Replace(".", "").Replace(",", ""), out var rVal) && rVal >= 1_000_000m)
                    {
                        explicitSalary = rVal;
                    }
                }
            }

            var baseSalary = explicitSalary ?? emp?.BaseSalary ?? 20_000_000m;
            var insSalary = explicitSalary.HasValue
                ? explicitSalary.Value
                : (emp?.InsuranceSalary > 0m ? emp.InsuranceSalary : baseSalary);

            var dependents = HrCopilotHelper.GetIntArg(arguments, "dependents", "dependentsCount");
            if (!dependents.HasValue)
            {
                var depMatch = DependentsRegex().Match(norm);
                if (depMatch.Success && int.TryParse(depMatch.Groups[1].Value, out var dVal))
                {
                    dependents = dVal;
                }
            }

            var region = HrCopilotHelper.GetIntArg(arguments, "wageRegion", "region");
            if (!region.HasValue)
            {
                if (norm.Contains("vung 4") || norm.Contains("vung iv")) region = 4;
                else if (norm.Contains("vung 3") || norm.Contains("vung iii")) region = 3;
                else if (norm.Contains("vung 2") || norm.Contains("vung ii")) region = 2;
                else region = emp?.WageRegion ?? 1;
            }

            var ot150 = HrCopilotHelper.GetDecimalArg(arguments, "otHours150", "otHours") ?? 0m;
            if (ot150 == 0m)
            {
                var otMatch = OtHoursRegex().Match(norm);
                if (otMatch.Success && decimal.TryParse(otMatch.Groups[1].Value.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var oVal))
                {
                    ot150 = oVal;
                }
            }

            var meal = HrCopilotHelper.GetDecimalArg(arguments, "mealAllowance")
                ?? (emp is not null && !explicitSalary.HasValue ? emp.MealAllowance : 0m);
            var taxableAllow = emp is not null && !explicitSalary.HasValue
                ? emp.TransportAllowance + emp.PhoneAllowance + emp.ResponsibilityAllowance
                : 0m;

            var calc = PayrollCalculator.Calculate(new PayrollCalcInput(
                BaseSalary: baseSalary,
                InsuranceSalary: insSalary,
                WageRegion: region.Value,
                DependentsCount: dependents ?? emp?.DependentsCount ?? 0,
                StandardDays: 26m,
                UnpaidDays: 0m,
                OtHours150: ot150,
                MealAllowance: meal,
                TaxableAllowances: taxableAllow));

            var subjectLabel = emp is not null && !explicitSalary.HasValue
                ? $"{emp.Code} ({emp.FullName})"
                : $"Mức lương {calc.GrossPay:N0} đ";

            var rows = new List<IReadOnlyList<string>>
            {
                new[] { "Đối tượng / Vùng lương", $"{subjectLabel} · Vùng {calc.WageRegion} · {calc.DependentsCount} NPT" },
                new[] { "Tổng thu nhập Gross", $"{calc.GrossPay:N0} đ" },
                new[] { "BHXH (8%) + BHYT (1.5%) + BHTN (1%)", $"{calc.TotalEmpIns:N0} đ (Trần BHXH: {calc.BhxhBhytBase:N0} đ)" },
                new[] { "Giảm trừ gia cảnh (BT + NPT)", $"{calc.PersonalDeduction + calc.DependentDeduction:N0} đ" },
                new[] { "Thu nhập tính thuế TNCN", $"{calc.AssessableIncome:N0} đ" },
                new[] { "Thuế TNCN lũy tiến 7 bậc", $"{calc.PitTax:N0} đ" },
                new[] { "Thực nhận (NET)", $"{calc.Net:N0} đ" },
                new[] { "Tổng chi phí NSDLĐ (CTC +23.5%)", $"{calc.TotalEmployerCost:N0} đ" }
            };

            return new CopilotToolResult(
                Summary: $"Giả lập lương VN 2026 ({subjectLabel}, {calc.DependentsCount} NPT): Gross {calc.GrossPay:N0} đ − BH NLĐ {calc.TotalEmpIns:N0} đ − Thuế TNCN {calc.PitTax:N0} đ = Thực nhận NET {calc.Net:N0} đ (Tổng chi phí NSDLĐ {calc.TotalEmployerCost:N0} đ).",
                Table: new CopilotTableData("Bảng tính lương NET/GROSS & BHXH/TNCN 2026", ["Khoản mục", "Số tiền / Chi tiết"], rows),
                ExportLinks:
                [
                    new CopilotExportLink("Xuất Excel Chi phí CTC", "xlsx", "/api/v1/export/payroll-cost.xlsx"),
                    new CopilotExportLink("In PDF BHXH & TNCN", "pdf", "/api/v1/export/bhxh-pit.pdf")
                ]);
        }
    }

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*(?:tr|trieu)\b", RegexOptions.IgnoreCase)]
    private static partial Regex MillionRegex();

    [GeneratedRegex(@"\b\d{1,3}(?:[.,]\d{3}){2,3}\b|\b\d{7,9}\b")]
    private static partial Regex RawVndRegex();

    [GeneratedRegex(@"(\d{1,2})\s*(?:nguoi phu thuoc|phu thuoc|npt)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DependentsRegex();

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*(?:gio ot|h ot|gio tang ca)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OtHoursRegex();
}

public sealed partial class CreateLeaveRequestDraftTool(IServiceScopeFactory scopeFactory, IHttpContextAccessor? httpAccessor = null) : IVinaCopilotTool
{
    public string Name => "create_leave_request_draft";
    public string DisplayName => "Lập đơn xin nghỉ phép (Nháp xác nhận)";
    public string Description => "Tạo đơn xin nghỉ phép mới cho nhân viên vào CSDL MiniHR (bắt buộc xác nhận qua Confirm Card trước khi lưu).";
    public CopilotAccessMode AccessMode => CopilotAccessMode.Mutating;
    public IReadOnlyList<string> AllowedRoles => ["Nhân viên", "C&B", "HR", "Admin", "Manager"];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "tao don xin nghi", "tao don nghi", "xin nghi phep", "don xin nghi",
        "dang ky nghi", "lap don nghi", "create leave", "tao phep"
    ];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("employeeCode", "string", "Mã nhân viên (vd: NV0002)", false),
        new("leaveType", "string", "Loại phép (Annual | Sick | Unpaid)", false, ["Annual", "Sick", "Unpaid"]),
        new("date", "string", "Ngày bắt đầu nghỉ (yyyy-MM-dd)", false),
        new("days", "integer", "Số ngày nghỉ", false),
        new("reason", "string", "Lý do nghỉ phép", false),
        new("query", "string", "Nội dung yêu cầu gốc", false)
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        var (scope, _) = HrCopilotHelper.CreateTenantScope(scopeFactory, httpAccessor, actor);
        using (scope)
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hrSvc = scope.ServiceProvider.GetRequiredService<IHrService>();

            var queryText = HrCopilotHelper.GetArg(arguments, "query") ?? string.Empty;
            var norm = VinaVietnameseIntentRouter.Normalize(queryText);

            var empCode = HrCopilotHelper.GetArg(arguments, "employeeCode", "code")
                ?? HrCopilotHelper.ExtractEmployeeCode(queryText);

            Employee? emp = null;
            if (!string.IsNullOrWhiteSpace(empCode))
            {
                emp = await db.Employees.FirstOrDefaultAsync(e => !e.IsDeleted && e.Code == empCode, ct);
            }
            if (emp is null && !string.IsNullOrWhiteSpace(queryText))
            {
                var allEmps = await db.Employees.AsNoTracking().Where(e => !e.IsDeleted && e.Status == EmpStatus.Active).OrderBy(e => e.Code).ToListAsync(ct);
                emp = allEmps.FirstOrDefault(e => norm.Contains(VinaVietnameseIntentRouter.Normalize(e.FullName)))
                    ?? allEmps.FirstOrDefault();
            }
            if (emp is null)
            {
                emp = await db.Employees.FirstOrDefaultAsync(e => !e.IsDeleted, ct);
            }
            if (emp is null)
            {
                return new CopilotToolResult("Không tìm thấy nhân viên hợp lệ trong hệ thống để tạo đơn nghỉ phép.");
            }

            var leaveTypeStr = HrCopilotHelper.GetArg(arguments, "leaveType") ?? string.Empty;
            var leaveType = leaveTypeStr.Equals("Sick", StringComparison.OrdinalIgnoreCase) || norm.Contains("nghi om") || norm.Contains("kham benh")
                ? LeaveType.Sick
                : (leaveTypeStr.Equals("Unpaid", StringComparison.OrdinalIgnoreCase) || norm.Contains("khong luong")
                    ? LeaveType.Unpaid
                    : LeaveType.Annual);

            var explicitDateStr = HrCopilotHelper.GetArg(arguments, "date");
            var hasExplicitDate = DateTime.TryParseExact(explicitDateStr, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate);
            var fromDate = hasExplicitDate
                ? parsedDate.Date
                : (norm.Contains("hom nay") ? VnTime.Today : VnTime.Today.AddDays(1));

            var daysCount = Math.Clamp(HrCopilotHelper.GetIntArg(arguments, "days", "quantity") ?? 1, 1, 10);
            var toDate = fromDate.AddDays(daysCount - 1);

            if (!hasExplicitDate)
            {
                var existingLeaves = await db.Leaves.AsNoTracking()
                    .Where(l => l.EmployeeId == emp.Id && (l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.PendingL2 || l.Status == LeaveStatus.Approved))
                    .ToListAsync(ct);

                for (var attempt = 0; attempt < 21; attempt++)
                {
                    var candFrom = fromDate.AddDays(attempt);
                    var candTo = candFrom.AddDays(daysCount - 1);
                    var overlaps = existingLeaves.Any(x => x.FromDate.Date <= candTo && x.ToDate.Date >= candFrom);
                    var hasWorkingDay = LeaveRequest.ComputeWorkingDays(candFrom, candTo, LeaveSession.FullDay) > 0m;
                    if (!overlaps && hasWorkingDay)
                    {
                        fromDate = candFrom;
                        toDate = candTo;
                        break;
                    }
                }
            }

            var reason = HrCopilotHelper.GetArg(arguments, "reason");
            if (string.IsNullOrWhiteSpace(reason))
            {
                var reasonMatch = ReasonRegex().Match(queryText);
                reason = reasonMatch.Success
                    ? reasonMatch.Groups[1].Value.Trim()
                    : (string.IsNullOrWhiteSpace(queryText) ? "Nghỉ phép (tạo qua HrCopilot)" : $"Tạo qua HrCopilot: {queryText}");
            }

            try
            {
                var leaveId = await hrSvc.FileLeaveAsync(new LeaveRequest
                {
                    EmployeeId = emp.Id,
                    Type = leaveType,
                    Session = LeaveSession.FullDay,
                    FromDate = fromDate,
                    ToDate = toDate,
                    Reason = reason
                });

                var leaveCode = $"LV-{leaveId:D4}";
                var effDays = LeaveRequest.ComputeWorkingDays(fromDate, toDate, LeaveSession.FullDay);
                var typeName = Ui.Leave(leaveType);

                return new CopilotToolResult(
                    Summary: $"Đã tạo đơn nghỉ phép {leaveCode} cho {emp.Code} ({emp.FullName}) · {typeName} · {fromDate:dd/MM/yyyy}–{toDate:dd/MM/yyyy} ({effDays:0.#} ngày công) · Lý do: {reason}.",
                    Table: new CopilotTableData(
                        "Đơn nghỉ phép vừa khởi tạo",
                        ["Mã đơn", "Nhân viên", "Loại phép", "Từ ngày", "Đến ngày", "Ngày công", "Trạng thái"],
                        [[leaveCode, $"{emp.Code} · {emp.FullName}", typeName, fromDate.ToString("dd/MM/yyyy"), toDate.ToString("dd/MM/yyyy"), $"{effDays:0.#}", "Chờ duyệt C1"]]),
                    ExportLinks:
                    [
                        new CopilotExportLink("Xuất Excel HR (.xlsx)", "xlsx", "/api/v1/export/hr.xlsx"),
                        new CopilotExportLink("In PDF Báo cáo HR", "pdf", "/api/v1/export/hr.pdf")
                    ],
                    EntityCode: leaveCode);
            }
            catch (InvalidOperationException ex)
            {
                return new CopilotToolResult($"Không thể tạo đơn nghỉ phép cho {emp.Code}: {ex.Message}");
            }
        }
    }

    [GeneratedRegex(@"(?:ly do|lý do|vi|vì)\s+(.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ReasonRegex();
}

public sealed class ListActiveCandidatesAndInterviewsTool(IServiceScopeFactory scopeFactory, IHttpContextAccessor? httpAccessor = null) : IVinaCopilotTool
{
    public string Name => "list_active_candidates_and_interviews";
    public string DisplayName => "Danh sách ứng viên & lịch phỏng vấn ATS";
    public string Description => "Tra cứu các vị trí đang tuyển dụng, ứng viên đang ở pipeline phỏng vấn/offer và điểm đánh giá Interview Scorecard.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Tuyển dụng", "HR", "Admin", "Manager"];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "ung vien", "tuyen dung", "phong van", "ats", "candidate",
        "scorecard", "vi tri dang tuyen", "ho so ung vien", "offer"
    ];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("keyword", "string", "Từ khóa tên ứng viên hoặc vị trí tuyển dụng", false),
        new("query", "string", "Câu hỏi gốc", false)
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        var (scope, _) = HrCopilotHelper.CreateTenantScope(scopeFactory, httpAccessor, actor);
        using (scope)
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hrSvc = scope.ServiceProvider.GetRequiredService<IHrService>();

            var reqs = await hrSvc.RequisitionsAsync();
            var openReqs = reqs.Count(r => r.Status is RequisitionStatus.Open or RequisitionStatus.Interviewing);

            var candidates = await hrSvc.CandidatesAsync();
            var activeCandidates = candidates
                .Where(c => c.Stage is not CandidateStage.Rejected and not CandidateStage.Hired)
                .ToList();

            var scorecards = await db.InterviewScorecards.AsNoTracking()
                .OrderByDescending(s => s.ScheduledAt)
                .ToListAsync(ct);

            var rows = activeCandidates.Take(10).Select(c =>
            {
                var cScores = scorecards.Where(s => s.CandidateId == c.Id).ToList();
                var avgScore = cScores.Count > 0 ? $"{cScores.Average(x => x.OverallScore):0.0}/10 ({cScores.Count} vòng)" : "Chưa chấm";
                var sal = c.OfferedSalary > 0 ? $"{c.OfferedSalary:N0} đ (Offer)" : $"{c.ExpectedSalary:N0} đ";
                return (IReadOnlyList<string>)
                [
                    c.Code,
                    c.FullName,
                    c.Requisition?.Title ?? "—",
                    Ui.CandStage(c.Stage).t,
                    avgScore,
                    sal
                ];
            }).ToList();

            var links = new List<CopilotExportLink>
            {
                new("Xuất Excel HR (.xlsx)", "xlsx", "/api/v1/export/hr.xlsx")
            };
            var offerCand = activeCandidates.FirstOrDefault(c => c.Stage == CandidateStage.OfferSent);
            if (offerCand is not null)
            {
                links.Add(new CopilotExportLink($"In Offer PDF ({offerCand.Code})", "pdf", $"/api/v1/export/candidates/{offerCand.Id}/offer.pdf"));
            }

            return new CopilotToolResult(
                Summary: $"ATS MiniHR hiện có {openReqs} vị trí đang mở tuyển, {activeCandidates.Count} ứng viên đang xử lý trên pipeline và {scorecards.Count} phiếu phỏng vấn (Scorecard).",
                Table: new CopilotTableData("Ứng viên & Lịch phỏng vấn ATS đang mở", ["Mã UV", "Ứng viên", "Vị trí", "Giai đoạn", "Điểm phỏng vấn", "Mức lương"], rows),
                ExportLinks: links);
        }
    }
}
