using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using Xunit;

namespace MiniHR.Tests;

public sealed class DomainWorkflowE2ETests
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task E2E_Onboarding_AttendanceOtLeave_ApprovalChain_PayrollExport_AndRbacBoundary()
    {
        using var factory = new HrPlatformWebFactory();

        // 0. RBAC Boundary: Unauthenticated callers get 401 Unauthorized
        using var anonClient = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/v1/employees")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.PostAsJsonAsync("/api/v1/payrolls", new { period = "2027-02" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/v1/export/hr.xlsx")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/v1/hr-suite/payroll-locks")).StatusCode);

        using var hrClient = factory.CreateRoleClient("HR", "C&B");
        using var managerClient = factory.CreateRoleClient("Manager");
        using var employeeClient = factory.CreateRoleClient("Nhân viên");

        // 1. Employee Onboarding: HR creates employee + onboarding checklist + completes task
        var depts = await hrClient.GetFromJsonAsync<JsonElement>("/api/v1/departments", JsonOpts);
        var deptId = depts[0].GetProperty("id").GetInt32();

        var createEmpResp = await hrClient.PostAsJsonAsync("/api/v1/employees", new
        {
            code = "NV-E2E-01",
            fullName = "Nguyễn Hoàng Minh E2E",
            position = "Kỹ sư Phần mềm",
            departmentId = deptId,
            phone = "0908111222",
            email = "minh.e2e@vinacore.vn",
            baseSalary = 20_800_000m,
            insuranceSalary = 20_800_000m,
            wageRegion = 1,
            dependentsCount = 1,
            mealAllowance = 730_000m,
            bankName = "Vietcombank",
            bankAccountNo = "0071000888999",
            annualLeaveDays = 12
        });
        Assert.Equal(HttpStatusCode.OK, createEmpResp.StatusCode);
        var empId = (await createEmpResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts)).GetProperty("id").GetInt32();

        var createClResp = await hrClient.PostAsJsonAsync("/api/v1/checklists", new
        {
            employeeId = empId,
            flowType = 0, // Onboarding
            title = "Onboarding NV-E2E-01",
            targetDate = "2027-02-20",
            notes = "Hồ sơ hội nhập E2E"
        });
        Assert.Equal(HttpStatusCode.OK, createClResp.StatusCode);
        var clId = (await createClResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts)).GetProperty("id").GetInt32();

        var checklistsDoc = await hrClient.GetFromJsonAsync<JsonElement>("/api/v1/checklists?q=NV-E2E-01", JsonOpts);
        var clRow = checklistsDoc.EnumerateArray().First(c => c.GetProperty("id").GetInt32() == clId);
        var firstItemId = clRow.GetProperty("items")[0].GetProperty("id").GetInt32();
        var toggleResp = await hrClient.PostAsync($"/api/v1/checklist-tasks/{firstItemId}/toggle", null);
        Assert.Equal(HttpStatusCode.OK, toggleResp.StatusCode);

        // 2. Attendance, Leave & OT Request (filed by Employee role)
        var checkInResp = await employeeClient.PostAsync($"/api/v1/attendances/{empId}/checkin", null);
        Assert.Equal(HttpStatusCode.OK, checkInResp.StatusCode);
        var checkOutResp = await employeeClient.PostAsync($"/api/v1/attendances/{empId}/checkout", null);
        Assert.Equal(HttpStatusCode.OK, checkOutResp.StatusCode);

        // Employee files 4-day annual leave (2027-02-15..2027-02-18 > 3 days => triggers L1 -> L2 approval chain)
        var fileLeaveResp = await employeeClient.PostAsJsonAsync("/api/v1/leaves", new
        {
            employeeId = empId,
            type = 0, // Annual
            session = 0, // FullDay
            fromDate = "2027-02-15",
            toDate = "2027-02-18",
            reason = "Giải quyết việc gia đình E2E"
        });
        Assert.Equal(HttpStatusCode.OK, fileLeaveResp.StatusCode);
        var leaveId = (await fileLeaveResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts)).GetProperty("id").GetInt32();

        // Employee files 4h weekday OT on Thursday 2027-02-18
        var fileOtResp = await employeeClient.PostAsJsonAsync("/api/v1/overtimes", new
        {
            employeeId = empId,
            workDate = "2027-02-18",
            hours = 4m,
            otType = 0, // Weekday150
            reason = "Triển khai bản phát hành E2E",
            submitImmediately = true
        });
        Assert.Equal(HttpStatusCode.OK, fileOtResp.StatusCode);
        var otId = (await fileOtResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts)).GetProperty("id").GetInt32();

        // 3. RBAC Boundary & Multi-Level Approval Chain (L1 Manager -> L2 HR/C&B)
        // Employee role MUST NOT self-approve leave, OT, create employees, or run payroll -> 403 Forbidden
        var empSelfApproveLeave = await employeeClient.PostAsJsonAsync($"/api/v1/leaves/{leaveId}/approve", new { approve = true, level = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, empSelfApproveLeave.StatusCode);

        var empSelfApproveOt = await employeeClient.PostAsJsonAsync($"/api/v1/overtimes/{otId}/approve", new { approve = true, level = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, empSelfApproveOt.StatusCode);

        var empRunPayroll = await employeeClient.PostAsJsonAsync("/api/v1/payrolls", new { period = "2027-02" });
        Assert.Equal(HttpStatusCode.Forbidden, empRunPayroll.StatusCode);

        var empCreateEmployee = await employeeClient.PostAsJsonAsync("/api/v1/employees", new { fullName = "Unauthorized User" });
        Assert.Equal(HttpStatusCode.Forbidden, empCreateEmployee.StatusCode);

        // Nhân viên không xem được lương, tài khoản và báo cáo lương của người khác
        foreach (var url in new[] { $"/api/v1/employees/{empId}", "/api/v1/payrolls", "/api/v1/reports/bhxh-pit", "/api/v1/export/hr.xlsx",
            $"/api/v1/export/employees/{empId}/payslip.pdf", "/api/v1/hr-suite/payroll-locks", "/api/v1/hr-suite/pit-05qtt", "/api/v1/hr-suite/d02-lt/export" })
            Assert.Equal(HttpStatusCode.Forbidden, (await employeeClient.GetAsync(url)).StatusCode);
        var directory = await employeeClient.GetStringAsync("/api/v1/employees");
        Assert.DoesNotContain("baseSalary", directory);
        Assert.DoesNotContain("bankAccountNo", directory);
        Assert.Contains("baseSalary", await hrClient.GetStringAsync("/api/v1/employees"));
        Assert.DoesNotContain("\"apiKey\":\"", await employeeClient.GetStringAsync("/api/v1/orgs"));
        var othersSlip = await employeeClient.PostAsJsonAsync("/api/v1/hr-suite/ess/payslip/unlock", new { employeeCode = "NV0002", pin = "0000", period = "2026-12" });
        Assert.Equal(HttpStatusCode.Forbidden, othersSlip.StatusCode);

        // Manager approves L1, then HR approves L2 for both Leave and OT
        var leaveL1 = await managerClient.PostAsJsonAsync($"/api/v1/leaves/{leaveId}/approve", new { approve = true, level = 1, approverName = "Trưởng BP" });
        Assert.Equal(HttpStatusCode.OK, leaveL1.StatusCode);
        var leaveL2 = await hrClient.PostAsJsonAsync($"/api/v1/leaves/{leaveId}/approve", new { approve = true, level = 2, approverName = "Giám đốc HR" });
        Assert.Equal(HttpStatusCode.OK, leaveL2.StatusCode);

        var otL1 = await managerClient.PostAsJsonAsync($"/api/v1/overtimes/{otId}/approve", new { approve = true, level = 1, approverName = "Trưởng BP" });
        Assert.Equal(HttpStatusCode.OK, otL1.StatusCode);
        var otL2 = await hrClient.PostAsJsonAsync($"/api/v1/overtimes/{otId}/approve", new { approve = true, level = 2, approverName = "C&B Lead" });
        Assert.Equal(HttpStatusCode.OK, otL2.StatusCode);

        // 4. Payroll Calculation, Close & Real Exports (.csv, .xlsx, .pdf)
        var runPayrollResp = await hrClient.PostAsJsonAsync("/api/v1/payrolls", new { period = "2027-02" });
        Assert.Equal(HttpStatusCode.OK, runPayrollResp.StatusCode);
        var runId = (await runPayrollResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts)).GetProperty("id").GetInt32();

        var payrollDetail = await hrClient.GetFromJsonAsync<JsonElement>($"/api/v1/payrolls/{runId}", JsonOpts);
        Assert.Equal("2027-02", payrollDetail.GetProperty("period").GetString());
        var empLine = payrollDetail.GetProperty("lines").EnumerateArray().First(l => l.GetProperty("employeeId").GetInt32() == empId);
        Assert.Equal(4m, empLine.GetProperty("overtimeHours").GetDecimal());
        Assert.True(empLine.GetProperty("overtimePay").GetDecimal() > 0m);
        Assert.True(empLine.GetProperty("grossPay").GetDecimal() > 20_800_000m);
        Assert.True(empLine.GetProperty("net").GetDecimal() > 0m);
        Assert.True(empLine.GetProperty("totalEmployerCost").GetDecimal() > empLine.GetProperty("grossPay").GetDecimal());

        var closeResp = await hrClient.PostAsync($"/api/v1/payrolls/{runId}/close", null);
        Assert.Equal(HttpStatusCode.OK, closeResp.StatusCode);

        var csvResp = await hrClient.GetAsync($"/api/v1/payrolls/{runId}/export");
        Assert.Equal(HttpStatusCode.OK, csvResp.StatusCode);
        var csvText = await csvResp.Content.ReadAsStringAsync();
        Assert.Contains("Nguyễn Hoàng Minh E2E", csvText);
        Assert.Contains("Đã chốt", csvText);

        var xlsxResp = await hrClient.GetAsync("/api/v1/export/payroll-cost.xlsx?period=2027-02");
        Assert.Equal(HttpStatusCode.OK, xlsxResp.StatusCode);
        var xlsxBytes = await xlsxResp.Content.ReadAsByteArrayAsync();
        Assert.Equal((byte)'P', xlsxBytes[0]);
        Assert.Equal((byte)'K', xlsxBytes[1]);
        using (var ms = new MemoryStream(xlsxBytes))
        using (var wb = new XLWorkbook(ms))
        {
            Assert.True(wb.Worksheets.Count >= 4);
        }

        var pdfResp = await hrClient.GetAsync($"/api/v1/export/employees/{empId}/payslip.pdf?period=2027-02");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.True(pdfBytes.Length > 1000);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));
    }
}
