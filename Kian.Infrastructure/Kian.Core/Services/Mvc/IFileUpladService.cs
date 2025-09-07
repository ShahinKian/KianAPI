using Microsoft.AspNetCore.Http;

namespace Kian.Core.Services.Mvc;

public interface IFileUpladService
{
    Task<string> FileUpload(IFormFile file, string location);
}
