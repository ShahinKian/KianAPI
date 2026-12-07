using System.Diagnostics.Metrics;
namespace Kian.InternetRadio.Api.Platform;
// Fixed operation/outcome values only; never label by tenant, user, asset or provider.
internal static class ClassroomOperationsMetrics
{
    private static readonly Meter Meter=new("Kian.Classroom","1.0");
    private static readonly Counter<long> Operations=Meter.CreateCounter<long>("kian.classroom.operations",unit:"{operation}",description:"Classroom worker operation outcomes");
    internal static void Record(string operation,string outcome)=>Operations.Add(1,
        new KeyValuePair<string,object?>("operation",operation),new KeyValuePair<string,object?>("outcome",outcome));
}
