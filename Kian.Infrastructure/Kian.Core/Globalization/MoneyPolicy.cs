#nullable enable
namespace Kian.Core.Globalization;

// Explicit supported settlement currencies; extend only with reviewed minor-unit metadata.
public static class MoneyPolicy
{
    private static readonly Dictionary<string,int> Units=new(StringComparer.Ordinal)
    {
        ["IRR"]=2,["EUR"]=2,["USD"]=2,["GBP"]=2,["TRY"]=2,["AED"]=2,["SAR"]=2,
        ["JPY"]=0,["KRW"]=0,["CNY"]=2,["INR"]=2,["CAD"]=2,["AUD"]=2,["CHF"]=2,
        ["KWD"]=3,["BHD"]=3,["OMR"]=3,["JOD"]=3,["IQD"]=3,["TND"]=3
    };
    public static bool Valid(string? currency,decimal amount)=>
        currency is not null && Units.TryGetValue(currency,out var scale) &&
        amount>=0 && amount<=999999999999999.9999m && decimal.Round(amount,scale)==amount;
    public static int? MinorUnits(string? currency)=>currency is not null && Units.TryGetValue(currency,out var scale)?scale:null;
}
