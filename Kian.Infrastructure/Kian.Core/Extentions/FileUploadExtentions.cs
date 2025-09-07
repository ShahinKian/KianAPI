using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Kian.Core.Extentions;

public static class FileUploadExtentions
{
    public static string GetFileSize(this IFormFile formFile)
    {
        if (formFile.Length <= 0) return string.Empty;
        double originalFileSize = Convert.ToDouble(formFile.Length / 1024);
        var fileSize = Math.Round(originalFileSize);
        return fileSize.ToString();
    }

    public static string GetFileExtension(this IFormFile file)
    {
        // استخراج پسوند فایل از FileName
        string fileExtension = Path.GetExtension(file.FileName);
        return fileExtension;
    }

    public static bool HasFile(this IFormFile formFile)
    {
        if(formFile==null || formFile.Length==0) return false;
        return true;
    }
}
