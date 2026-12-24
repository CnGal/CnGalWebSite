using System;

namespace CnGalWebSite.Extensions
{
    public static class DateTimeExtension
    {
        /// <summary>
        /// 将时间间隔格式化为紧凑字符串
        /// </summary>
        public static string ToOmitString(this TimeSpan now)
        {
            if (now.TotalSeconds < 1)
            {
                return $"{now.TotalMilliseconds:0.0} ms";
            }
            else if (now.TotalMinutes < 10)
            {
                return $"{now.TotalSeconds:0.0} s";
            }
            else if (now.TotalHours < 3)
            {
                return $"{now.TotalMinutes:0.0} min";
            }
            else if (now.TotalDays < 2)
            {
                return $"{now.TotalHours:0.0} h";
            }
            else
            {
                return $"{now.Days:0.0} day";
            }
        }

        public static long ToUnixTimeMilliseconds(this DateTime time)
        {
            return new DateTimeOffset(time).ToUnixTimeMilliseconds();
        }

        public static long ToUnixTimeMilliseconds(this DateOnly time)
        {
            return new DateTimeOffset(time.ToDateTime(new TimeOnly(0))).ToUnixTimeMilliseconds();
        }
    }
}
