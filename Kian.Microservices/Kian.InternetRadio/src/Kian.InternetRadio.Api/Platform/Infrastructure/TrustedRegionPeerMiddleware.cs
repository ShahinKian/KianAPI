#nullable enable
using System.Net;
using Kian.Core.Globalization;
namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Capture the peer before application-level forwarded-header middleware.
 public sealed class TrustedRegionPeerMiddleware(RequestDelegate next)
 {
     internal const string PeerKey="Kian.TrustedRegionPeer";
     public Task InvokeAsync(HttpContext context)
     {
         context.Items[PeerKey]=context.Connection.RemoteIpAddress;
         return next(context);
     }
 }
