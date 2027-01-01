#nullable enable
using System.Text.Json;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
// Called only after the existing webhook receiver verifies the JWT and raw body.
internal static class ClassroomCaptureEvidence
{
    private static bool Field(JsonElement obj,string camel,string snake,out JsonElement v){v=default;return obj.ValueKind==JsonValueKind.Object&&(obj.TryGetProperty(camel,out v)||obj.TryGetProperty(snake,out v));}
    private static string? Text(JsonElement obj,string camel,string snake)=>Field(obj,camel,snake,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
    private static long? Number(JsonElement v)
    {
        if(v.ValueKind==JsonValueKind.Number&&v.TryGetInt64(out var n))return n;
        if(v.ValueKind==JsonValueKind.String&&long.TryParse(v.GetString(),System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out var m))return m;
        return null;
    }
    private static int TerminalStatus(JsonElement state)
    {
        if(state.ValueKind==JsonValueKind.String)
            return state.GetString() switch{
                "EGRESS_COMPLETE"=>3,"EGRESS_FAILED"=>4,"EGRESS_ABORTED"=>5,"EGRESS_LIMIT_REACHED"=>6,_=>0};
        return state.ValueKind==JsonValueKind.Number && state.TryGetInt32(out var status)?status:0;
    }
    internal static async Task<IResult> Receive(JsonElement root,LearningDbContext db,CancellationToken ct,bool recoverUnknown=false)
    {
        if(!Field(root,"egressInfo","egress_info",out var info)||info.ValueKind!=JsonValueKind.Object)return Results.BadRequest();
        var room=Text(info,"roomName","room_name");var parts=room?.Split('-');
        if(parts is not {Length:4} || !string.Equals(parts[0], "kian", StringComparison.Ordinal) || !Guid.TryParseExact(parts[1],"N",out var tenant) ||
            !Guid.TryParseExact(parts[2],"N",out var course) || !Guid.TryParseExact(parts[3],"N",out var session) || !string.Equals(room, $"kian-{tenant:N}-{course:N}-{session:N}", StringComparison.Ordinal))return Results.NoContent();
        var id=Text(info,"egressId","egress_id");
        if(id is not {Length:>0 and <=100} || !id.All(ch=>char.IsAsciiLetterOrDigit(ch)||ch=='_'||ch=='-'))return Results.BadRequest();
        if(!info.TryGetProperty("status",out var state))return Results.BadRequest();
        var status=TerminalStatus(state);
        if(status is <3 or >6)return Results.NoContent();
        var query=db.ClassroomCaptures.Where(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session);
        var row=await query.AsNoTracking().SingleOrDefaultAsync(ct);
        if(row is null)return Results.NoContent();
        if(row.ProviderId is not null && !string.Equals(row.ProviderId,id,StringComparison.Ordinal))return Results.NoContent();
        // Room alone is insufficient; only successful evidence with exact attempt-specific output can recover an unknown ID.
        if(row.ProviderId is null && (!recoverUnknown || status!=3 || row.State is not ("Starting" or "Uncertain") ||
            row.UpdatedUtc>DateTimeOffset.UtcNow.AddMinutes(-2)))return Results.Conflict();
        long? size=null;
        if(status==3)
        {
            if(!Field(info,"fileResults","file_results",out var files)||files.ValueKind!=JsonValueKind.Array||files.GetArrayLength()!=1)return Results.BadRequest();
            var file=files[0];
            if(!string.Equals(Text(file,"filename","filename"), ClassroomCaptureEndpoints.OutputPath(tenant,course,session,row.Id), StringComparison.Ordinal) ||
                !Field(file,"size","size",out var bytes) || (size=Number(bytes)) is null or <=0)return Results.BadRequest();
        }
        if(row.TerminalEvidenceUtc!=null)return row.TerminalStatus==status && row.ReportedBytes==size?Results.NoContent():Results.Conflict();
        var now=DateTimeOffset.UtcNow;
        if(row.ProviderId is null)
        {
            var recovered=await query.Where(x=>x.Id==row.Id && x.ProviderId==null && x.TerminalEvidenceUtc==null &&
                x.UpdatedUtc==row.UpdatedUtc && (x.State=="Starting" || x.State=="Uncertain"))
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ProviderId,id).SetProperty(x=>x.State,"Accepted")
                    .SetProperty(x=>x.UpdatedUtc,now).SetProperty(x=>x.TerminalEvidenceUtc,(DateTimeOffset?)now)
                    .SetProperty(x=>x.TerminalStatus,(int?)status).SetProperty(x=>x.ReportedBytes,size),ct);
            return recovered==1?Results.NoContent():Results.Conflict();
        }
        var changed=await query.Where(x=>x.ProviderId==id && x.TerminalEvidenceUtc==null)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.TerminalEvidenceUtc,(DateTimeOffset?)now).SetProperty(x=>x.TerminalStatus,(int?)status).SetProperty(x=>x.ReportedBytes,size),ct);
        return changed==1?Results.NoContent():Results.Conflict();
    }
}
