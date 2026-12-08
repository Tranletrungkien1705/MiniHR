using MiniHR.Models;

namespace MiniHR.Services;

public static class Ui
{
    public static (string t, string css) Emp(EmpStatus s) => s switch
    {
        EmpStatus.Active => ("Đang làm", "success"),
        EmpStatus.OnLeave => ("Nghỉ phép", "warning"),
        EmpStatus.Resigned => ("Đã nghỉ việc", "secondary"),
        _ => (s.ToString(), "secondary")
    };

    public static string Leave(LeaveType t) => t switch
    {
        LeaveType.Annual => "Phép năm",
        LeaveType.Sick => "Nghỉ ốm",
        LeaveType.Unpaid => "Không lương",
        LeaveType.Maternity => "Thai sản",
        _ => t.ToString()
    };

    public static string LeaveSessionName(LeaveSession s) => s switch
    {
        LeaveSession.Morning => "Buổi sáng (0.5)",
        LeaveSession.Afternoon => "Buổi chiều (0.5)",
        _ => "Cả ngày"
    };

    public static (string t, string css) LeaveSt(LeaveStatus s) => s switch
    {
        LeaveStatus.Pending => ("Chờ duyệt C1", "warning"),
        LeaveStatus.PendingL2 => ("Chờ duyệt C2 (HR)", "info"),
        LeaveStatus.Approved => ("Đã duyệt", "success"),
        LeaveStatus.Rejected => ("Từ chối", "danger"),
        LeaveStatus.Cancelled => ("Đã hủy", "secondary"),
        _ => (s.ToString(), "secondary")
    };

    public static string OtTypeName(OtType t) => t switch
    {
        OtType.Weekend200 => "Cuối tuần (200%)",
        OtType.Holiday300 => "Ngày lễ (300%)",
        _ => "Ngày thường (150%)"
    };

    public static (string t, string css) OtSt(OvertimeStatus s) => s switch
    {
        OvertimeStatus.Draft => ("Nháp", "secondary"),
        OvertimeStatus.PendingL1 => ("Chờ duyệt C1", "warning"),
        OvertimeStatus.PendingL2 => ("Chờ duyệt C2 (HR)", "info"),
        OvertimeStatus.Approved => ("Đã duyệt", "success"),
        OvertimeStatus.Rejected => ("Từ chối", "danger"),
        OvertimeStatus.Cancelled => ("Đã hủy", "secondary"),
        _ => (s.ToString(), "secondary")
    };

    public static (string t, string css) CommSt(CommissionStatus s) => s switch
    {
        CommissionStatus.Draft => ("Nháp", "secondary"),
        CommissionStatus.Pending => ("Chờ duyệt", "warning"),
        CommissionStatus.Approved => ("Đã duyệt", "success"),
        CommissionStatus.Rejected => ("Từ chối", "danger"),
        CommissionStatus.Paid => ("Đã chi trả", "primary"),
        _ => (s.ToString(), "secondary")
    };
}
