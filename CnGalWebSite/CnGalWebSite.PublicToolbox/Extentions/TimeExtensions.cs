using CnGalWebSite.Core.Extensions;
using System;

namespace CnGalWebSite.PublicToolbox.Extentions
{
    public static class TimeExtensions
    {
        public static DateTime ToCstTime(this DateTime time) => time;

        public static string ToTimeFromNowString(this DateTime time) => TimeFormatExtensions.FormatElapsedFrom(time, DateTime.Now);
    }
}
