namespace MiniHR.Services;

public static class VnTime
{
    private static readonly TimeZoneInfo Tz = ResolveTz();

    private static TimeZoneInfo ResolveTz()
    {
        foreach (var id in new[] { "SE Asia Standard Time", "Asia/Ho_Chi_Minh" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException ex) { Serilog.Log.Debug(ex, "VnTime: không tìm thấy múi giờ hệ thống {TimeZoneId}, thử định danh dự phòng.", id); }
            catch (InvalidTimeZoneException ex) { Serilog.Log.Debug(ex, "VnTime: dữ liệu múi giờ hệ thống {TimeZoneId} không hợp lệ, thử định danh dự phòng.", id); }
        }
        return TimeZoneInfo.CreateCustomTimeZone("VN", TimeSpan.FromHours(7), "Vietnam Standard Time", "Vietnam Standard Time");
    }

    public static DateTime Now => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Tz), DateTimeKind.Unspecified);
    public static DateTime Today => Now.Date;
    public static string CurrentPeriod => Today.ToString("yyyy-MM");
}
