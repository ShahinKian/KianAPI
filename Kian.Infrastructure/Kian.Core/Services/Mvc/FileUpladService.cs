using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace Kian.Core.Services.Mvc;

public class FileUpladService : IFileUpladService
{
    private readonly IWebHostEnvironment _webHostEnvironment;

    public FileUpladService(IWebHostEnvironment webHostEnvironment)
    {
        this._webHostEnvironment = webHostEnvironment;
    }
    public async Task<string> FileUpload(IFormFile file, string location)
    {
         string webUploadPath = "";

        if (file != null && file.Length > 0)
        {
            var fileName = Path.GetFileName(file.FileName);
            
            string categoryFolder=DateTime.UtcNow.ToString("MMyyyy");
            string uploadFolder = Path.Combine(this._webHostEnvironment.WebRootPath, @"Uploads\",categoryFolder);
            if (!Directory.Exists(uploadFolder))
            {
                Directory.CreateDirectory(uploadFolder);
            }
            string uploadPath = Path.Combine(uploadFolder,location);

            if (!Directory.Exists(uploadPath))
            {
                Directory.CreateDirectory(uploadPath);
            }

            fileName = $@"{DateTime.UtcNow.Ticks}{Path.GetExtension(fileName)}";

            var filePath = Path.Combine(
                uploadPath,
                fileName
            );

            using (Stream fileStream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(fileStream);
            }

            webUploadPath = $"/Uploads/{categoryFolder}/{location}/{fileName}";
           
        }

        return webUploadPath;
    }
}
