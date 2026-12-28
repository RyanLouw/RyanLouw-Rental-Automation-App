using System.Globalization;
namespace RLRentalApp.Web.Services;

public static class ProcessingMonth
{
    public static bool TryParse(string? text,out DateOnly month)
    {
        if (string.IsNullOrEmpty(text))
        {
            var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(2));
            month=new DateOnly(today.Year,today.Month,1);
            return true;
        }
        return DateOnly.TryParseExact(text+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out month)
            && month.Year is >=1900 and <=9998;
    }
}
