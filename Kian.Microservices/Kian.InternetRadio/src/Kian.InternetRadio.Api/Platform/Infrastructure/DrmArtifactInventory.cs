#nullable enable
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record DrmArtifactInventory(Guid TenantId,Guid AssetId,string PackageRef,string Scheme,DrmArtifactEntry[] Artifacts);
