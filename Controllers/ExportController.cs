using Microsoft.AspNetCore.Mvc;
using MiniHR.Services;

namespace MiniHR.Controllers;

[ApiController]
[Route("api/v1/export")]
public class ExportController(IHrExportService exportSvc) : ControllerBase
{
    [HttpGet("hr.xlsx")]
    public async Task<IActionResult> ExportExcel()
    {
        var bytes = await exportSvc.ExportExcelAsync();
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"MiniHR-BaoCao-{VnTime.Today:yyyyMMdd}.xlsx");
    }

    [HttpGet("hr.pdf")]
    public async Task<IActionResult> ExportPdf()
    {
        var bytes = await exportSvc.ExportSummaryPdfAsync();
        return File(bytes, "application/pdf", $"MiniHR-BaoCao-{VnTime.Today:yyyyMMdd}.pdf");
    }

    [HttpGet("employees/{id:int}/payslip.pdf")]
    public async Task<IActionResult> ExportEmployeePayslip(int id)
    {
        var bytes = await exportSvc.ExportEmployeePayslipPdfAsync(id);
        if (bytes == null) return NotFound(new { error = "Không tìm thấy nhân viên." });
        return File(bytes, "application/pdf", $"PhieuLuong-NV{id}-{VnTime.Today:yyyyMM}.pdf");
    }

    [HttpGet("payroll-cost.xlsx")]
    public async Task<IActionResult> ExportPayrollCostExcel([FromQuery] string? period)
    {
        var bytes = await exportSvc.ExportPayrollCostExcelAsync(period);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"MiniHR-ChiPhiCTC-{period ?? VnTime.CurrentPeriod}.xlsx");
    }

    [HttpGet("payroll-cost.pdf")]
    public async Task<IActionResult> ExportPayrollCostPdf([FromQuery] string? period)
    {
        var bytes = await exportSvc.ExportPayrollCostPdfAsync(period);
        return File(bytes, "application/pdf", $"MiniHR-ChiPhiCTC-{period ?? VnTime.CurrentPeriod}.pdf");
    }
}
