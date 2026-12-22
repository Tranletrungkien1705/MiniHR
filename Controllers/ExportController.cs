using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniHR.Services;

namespace MiniHR.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/export")]
public class ExportController(IHrExportService exportSvc, EmployeeSelfService ess) : ControllerBase
{
    [HttpGet("hr.xlsx")]
    public async Task<IActionResult> ExportExcel()
    {
        if (!HrAccess.CanSeePay(User)) return Forbid();
        var bytes = await exportSvc.ExportExcelAsync();
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"MiniHR-BaoCao-{VnTime.Today:yyyyMMdd}.xlsx");
    }

    [HttpGet("hr.pdf")]
    public async Task<IActionResult> ExportPdf()
    {
        if (!HrAccess.CanSeePay(User)) return Forbid();
        var bytes = await exportSvc.ExportSummaryPdfAsync();
        return File(bytes, "application/pdf", $"MiniHR-BaoCao-{VnTime.Today:yyyyMMdd}.pdf");
    }

    [HttpGet("employees/{id:int}/profile.pdf")]
    public async Task<IActionResult> ExportEmployeeProfile(int id)
    {
        if (!HrAccess.CanSeePay(User)) return Forbid();
        var bytes = await exportSvc.ExportEmployeeProfilePdfAsync(id);
        if (bytes == null) return NotFound(new { error = "Không tìm thấy nhân viên." });
        return File(bytes, "application/pdf", $"HoSoNhanSu-NV{id}-{VnTime.Today:yyyyMMdd}.pdf");
    }

    [HttpGet("employees/{id:int}/payslip.pdf")]
    public async Task<IActionResult> ExportEmployeePayslip(int id, [FromQuery] string? period = null)
    {
        if (!HrAccess.CanSeePay(User) && (await ess.ResolveSelfEmployeeAsync(User))?.Id != id) return Forbid();
        var bytes = await exportSvc.ExportEmployeePayslipPdfAsync(id, period);
        if (bytes == null) return NotFound(new { error = "Không tìm thấy nhân viên." });
        return File(bytes, "application/pdf", $"PhieuLuong-NV{id}-{period ?? VnTime.Today.ToString("yyyyMM")}.pdf");
    }

    [HttpGet("candidates/{id:int}/offer.pdf")]
    public async Task<IActionResult> ExportCandidateOffer(int id)
    {
        if (!HrAccess.CanSeePay(User, "Tuyển dụng")) return Forbid();
        var bytes = await exportSvc.ExportOfferLetterPdfAsync(id);
        if (bytes == null) return NotFound(new { error = "Không tìm thấy ứng viên." });
        return File(bytes, "application/pdf", $"OfferLetter-UV{id}-{VnTime.Today:yyyyMMdd}.pdf");
    }

    [HttpGet("bhxh-pit.xlsx")]
    public async Task<IActionResult> ExportComplianceExcel([FromQuery] string? period)
    {
        if (!HrAccess.CanSeePay(User)) return Forbid();
        var bytes = await exportSvc.ExportComplianceSummaryExcelAsync(period);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"MiniHR-BHXH-TNCN-{period ?? VnTime.CurrentPeriod}.xlsx");
    }

    [HttpGet("bhxh-pit.pdf")]
    public async Task<IActionResult> ExportCompliancePdf([FromQuery] string? period)
    {
        if (!HrAccess.CanSeePay(User)) return Forbid();
        var bytes = await exportSvc.ExportComplianceSummaryPdfAsync(period);
        return File(bytes, "application/pdf", $"MiniHR-BHXH-TNCN-{period ?? VnTime.CurrentPeriod}.pdf");
    }

    [HttpGet("payroll-cost.xlsx")]
    public async Task<IActionResult> ExportPayrollCostExcel([FromQuery] string? period)
    {
        if (!HrAccess.CanSeePay(User)) return Forbid();
        var bytes = await exportSvc.ExportPayrollCostExcelAsync(period);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"MiniHR-ChiPhiCTC-{period ?? VnTime.CurrentPeriod}.xlsx");
    }

    [HttpGet("payroll-cost.pdf")]
    public async Task<IActionResult> ExportPayrollCostPdf([FromQuery] string? period)
    {
        if (!HrAccess.CanSeePay(User)) return Forbid();
        var bytes = await exportSvc.ExportPayrollCostPdfAsync(period);
        return File(bytes, "application/pdf", $"MiniHR-ChiPhiCTC-{period ?? VnTime.CurrentPeriod}.pdf");
    }

    [HttpPost("table.xlsx")]
    [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public IActionResult ExportTableExcel([FromBody] HrExportTableRequest req)
    {
        if (req.Columns is null || req.Columns.Count == 0)
            return BadRequest(new { error = "Cần danh sách Columns." });
        var bytes = exportSvc.ExportTableExcel(req);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"MiniHR-Export-{VnTime.Today:yyyyMMdd}.xlsx");
    }

    [HttpPost("table.pdf")]
    [Produces("application/pdf")]
    public IActionResult ExportTablePdf([FromBody] HrExportTableRequest req)
    {
        if (req.Columns is null || req.Columns.Count == 0)
            return BadRequest(new { error = "Cần danh sách Columns." });
        var bytes = exportSvc.ExportTablePdf(req);
        return File(bytes, "application/pdf", $"MiniHR-Export-{VnTime.Today:yyyyMMdd}.pdf");
    }
}
