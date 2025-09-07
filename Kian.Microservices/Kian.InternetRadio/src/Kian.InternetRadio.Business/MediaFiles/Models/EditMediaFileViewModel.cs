using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.AspNetCore.Http;


namespace Kian.InternetRadio.Business.MediaFiles.Models;

public class EditMediaFileViewModel:BaseDto
{
    public string FileName { get; set; }
    public string FilePath { get; set; }
    public IFormFile MediaFile { get; set; }
    public FileType FileType { get; set; } 
    public MediaFormat Format { get; set; }
    public long FileSize { get; set; } 
    public TimeSpan Duration { get; set; }
    public int? Bitrate { get; set; } 
    public string Resolution { get; set; } 
    public bool IsMainFile { get; set; }
    public Guid? SingleContentId { get; set; }
    public Guid? EpisodeId { get; set; }
    public string StorageProvider { get; set; } 
    public string Checksum { get; set; }
    public int Order { get; set; }
    public Language Language { get; set; } 
}
