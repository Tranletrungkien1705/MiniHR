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

    public static (string t, string css) ReqSt(RequisitionStatus s) => s switch
    {
        RequisitionStatus.Draft => ("Nháp", "secondary"),
        RequisitionStatus.Open => ("Đang tuyển", "primary"),
        RequisitionStatus.Interviewing => ("Đang phỏng vấn", "info"),
        RequisitionStatus.Closed => ("Đã đóng", "success"),
        RequisitionStatus.Cancelled => ("Đã hủy", "danger"),
        _ => (s.ToString(), "secondary")
    };

    public static (string t, string css) CandStage(CandidateStage s) => s switch
    {
        CandidateStage.Applied => ("Mới nộp CV", "secondary"),
        CandidateStage.Screening => ("Sàng lọc CV", "info"),
        CandidateStage.Interview1 => ("Phỏng vấn V1", "info"),
        CandidateStage.TechnicalTest => ("Bài test Chuyên môn", "warning"),
        CandidateStage.FinalInterview => ("Phỏng vấn GĐ", "warning"),
        CandidateStage.OfferSent => ("Đã gửi Offer", "primary"),
        CandidateStage.Hired => ("Đã nhận việc", "success"),
        CandidateStage.Rejected => ("Không phù hợp", "danger"),
        _ => (s.ToString(), "secondary")
    };

    public static (string t, string css) RecText(InterviewRecommendation r) => r switch
    {
        InterviewRecommendation.StrongHire => ("Rất nên tuyển", "success"),
        InterviewRecommendation.Hire => ("Đề xuất tuyển", "primary"),
        InterviewRecommendation.Hold => ("Cân nhắc thêm", "warning"),
        InterviewRecommendation.NoHire => ("Không đạt", "danger"),
        _ => (r.ToString(), "secondary")
    };

    public static (string t, string css) CheckSt(ChecklistStatus s) => s switch
    {
        ChecklistStatus.NotStarted => ("Chưa bắt đầu", "secondary"),
        ChecklistStatus.InProgress => ("Đang thực hiện", "warning"),
        ChecklistStatus.Completed => ("Hoàn tất", "success"),
        _ => (s.ToString(), "secondary")
    };

    public static (string t, string css) PerfRevSt(PerformanceReviewStatus s) => s switch
    {
        PerformanceReviewStatus.Draft => ("Mục tiêu Nháp", "secondary"),
        PerformanceReviewStatus.SelfSubmitted => ("NV đã tự chấm", "info"),
        PerformanceReviewStatus.ManagerReviewed => ("QL đã đánh giá", "warning"),
        PerformanceReviewStatus.Calibrated => ("Đã hiệu chuẩn", "primary"),
        PerformanceReviewStatus.Acknowledged => ("NV đã xác nhận", "success"),
        _ => (s.ToString(), "secondary")
    };
}
