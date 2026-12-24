using System;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CnGalWebSite.Core.Json
{
    /// <summary>
    /// API 端统一使用的 UTC DateTime 转换器（显式使用 InvariantCulture 解析）。
    /// </summary>
    public class UtcDateTimeJsonConverter : JsonConverter<DateTime>
    {
        public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            Debug.Assert(typeToConvert == typeof(DateTime));
            var str = reader.GetString() ?? string.Empty;
            var dt = DateTime.Parse(str, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            return dt.ToUniversalTime();
        }

        public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
        {
            if (value.Kind == DateTimeKind.Unspecified)
            {
                value = value.ToUniversalTime();
            }

            writer.WriteStringValue(value.ToString("O", CultureInfo.InvariantCulture));
        }
    }

    public class UtcNullableDateTimeJsonConverter : JsonConverter<DateTime?>
    {
        public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            Debug.Assert(typeToConvert == typeof(DateTime?));
            var str = reader.GetString();
            return str == null
                ? null
                : DateTime.Parse(str, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();
        }

        public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
        {
            if (value == null)
            {
                writer.WriteNullValue();
                return;
            }

            var actual = value.Value;
            if (actual.Kind == DateTimeKind.Unspecified)
            {
                actual = actual.ToUniversalTime();
            }

            writer.WriteStringValue(actual.ToString("O", CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// 前端/客户端统一使用的本地时间 DateTime 转换器（显式使用 InvariantCulture 解析）。
    /// </summary>
    public class LocalDateTimeJsonConverter : JsonConverter<DateTime>
    {
        public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            Debug.Assert(typeToConvert == typeof(DateTime));
            var str = reader.GetString() ?? string.Empty;
            var dt = DateTime.Parse(str, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            return dt.ToLocalTime();
        }

        public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
        {
            if (value.Kind == DateTimeKind.Unspecified)
            {
                value = value.ToLocalTime();
            }

            writer.WriteStringValue(value.ToString("O", CultureInfo.InvariantCulture));
        }
    }

    public class LocalNullableDateTimeJsonConverter : JsonConverter<DateTime?>
    {
        public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            Debug.Assert(typeToConvert == typeof(DateTime?));
            var str = reader.GetString();
            return str == null
                ? null
                : DateTime.Parse(str, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToLocalTime();
        }

        public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
        {
            if (value == null)
            {
                writer.WriteNullValue();
                return;
            }

            var actual = value.Value;
            if (actual.Kind == DateTimeKind.Unspecified)
            {
                actual = actual.ToLocalTime();
            }

            writer.WriteStringValue(actual.ToString("O", CultureInfo.InvariantCulture));
        }
    }
}
