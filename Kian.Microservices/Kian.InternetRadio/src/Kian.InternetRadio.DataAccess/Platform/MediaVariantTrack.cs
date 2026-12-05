namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class MediaVariantTrack
{
    public Guid TenantId {get;set;}
    public Guid AssetId {get;set;}
    public Guid VariantId {get;set;}
    public string Rendition {get;set;}="";
    public int SourceIndex {get;set;}
    public string Kind {get;set;}="";
    public string Language {get;set;}="";
    public bool IsDefault {get;set;}
    public bool Original {get;set;}
    public bool Dubbed {get;set;}
    public bool AudioDescription {get;set;}
    public bool HearingImpaired {get;set;}
    public bool Forced {get;set;}
}
