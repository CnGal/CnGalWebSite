using System;

namespace CnGalWebSite.Core.Extensions
{
    public static class TimeFormatExtensions
    {
        /// <summary>
        /// 计算目标时间相对于基准时间的中文友好间隔描述。
        /// </summary>
        public static string FormatElapsedFrom(DateTime targetTime, DateTime referenceNow)
        {
            var timeSpan = referenceNow - targetTime;

            if (timeSpan.TotalDays > 365)
            {
                return (int)(timeSpan.TotalDays / 365) + "年前";
            }

            if (timeSpan.TotalDays > 30)
            {
                return (int)(timeSpan.TotalDays / 30) + "个月前";
            }

            if (timeSpan.TotalHours > 24)
            {
                return (int)(timeSpan.TotalHours / 24) + "天前";
            }

            if (timeSpan.TotalMinutes > 60)
            {
                return (int)(timeSpan.TotalMinutes / 60) + "小时前";
            }

            if (timeSpan.TotalSeconds > 60)
            {
                return (int)(timeSpan.TotalSeconds / 60) + "分钟前";
            }

            return (int)timeSpan.TotalSeconds + "秒前";
        }
    }
}
