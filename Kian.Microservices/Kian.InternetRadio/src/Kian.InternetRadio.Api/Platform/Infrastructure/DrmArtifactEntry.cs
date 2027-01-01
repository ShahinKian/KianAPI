#nullable enable
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record DrmArtifactEntry(string Id,string Kind,string Sha256,int Length);
