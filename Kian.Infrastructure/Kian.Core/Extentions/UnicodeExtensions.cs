using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Kian.Core.Extentions;

public static class UnicodeExtensions
{
        public static string RemoveDiacritics(this string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var normalizedString = text.Normalize(NormalizationForm.FormKC);
        var stringBuilder = new StringBuilder();

        foreach (var c in normalizedString)
        {
            var unicodeCategory = CharUnicodeInfo.GetUnicodeCategory(c);
            if (unicodeCategory != UnicodeCategory.NonSpacingMark)
            {
                stringBuilder.Append(c);
            }
        }

        return stringBuilder.ToString().Normalize(NormalizationForm.FormC);
    }

    public static string CleanUnderLines(this string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        const char chr1600 = (char)1600; //ـ=1600
        const char chr8204 = (char)8204; //‌=8204

        return text.Replace(chr1600.ToString(), "", StringComparison.Ordinal)
            .Replace(chr8204.ToString(), "", StringComparison.Ordinal);
    }

    public static string RemovePunctuation(this string text)
    {
        return string.IsNullOrWhiteSpace(text)
            ? string.Empty
            : new string(text.Where(c => !char.IsPunctuation(c)).ToArray());
    }

    //format to string timespan
    public static string ConvertTimeSpanToString(this TimeSpan timeSpan)
    {

        var resultFormatToString = string.Format(
            "{0:00}:{1:00}:{2:00}", 
            timeSpan.Hours, 
            timeSpan.Minutes, 
            timeSpan.Seconds);
            
        return resultFormatToString;
    }
}
