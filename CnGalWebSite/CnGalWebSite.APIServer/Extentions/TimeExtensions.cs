using CnGalWebSite.Core.Extensions;
using System;

namespace CnGalWebSite.APIServer.Extentions
{
    public static class TimeExtensions
    {
        public static DateTime ToCstTime(this DateTime time) => time.ToUniversalTime();

        public static string ToTimeFromNowString(this DateTime time) => TimeFormatExtensions.FormatElapsedFrom(time, DateTime.UtcNow);
    }
}
