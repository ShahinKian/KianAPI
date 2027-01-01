#nullable enable
namespace Kian.Core.Globalization;
public sealed record ChargeBreakdown(decimal Subtotal,decimal Discount,decimal Tax,decimal Total);
public static class ChargePolicy
{
    public static bool ValidRule(string currency,string kind,decimal value,decimal tax)=>
        MoneyPolicy.MinorUnits(currency) is not null && tax>=0 && tax<=100 && decimal.Round(tax,4)==tax &&
        (kind switch {"None"=>value==0,"Percent"=>value>=0 && value<=100 && decimal.Round(value,4)==value,
            "Fixed"=>MoneyPolicy.Valid(currency,value),_=>false});
    public static bool TryCalculate(string currency,decimal subtotal,string kind,decimal value,decimal tax,out ChargeBreakdown result)
    {
        result=new(0,0,0,0);
        if(!MoneyPolicy.Valid(currency,subtotal) || !ValidRule(currency,kind,value,tax))return false;
        var scale=MoneyPolicy.MinorUnits(currency)!.Value;
        decimal Round(decimal amount)=>decimal.Round(amount,scale,MidpointRounding.AwayFromZero);
        var discount=kind switch
        {
            "Percent"=>Round(subtotal*value/100),
            "Fixed"=>value,
            _=>0m
        };
        if(discount>subtotal)return false;
        var taxable=subtotal-discount;
        var charge=Round(taxable*tax/100);
        var total=taxable+charge;
        if(!MoneyPolicy.Valid(currency,total))return false;
        result=new(subtotal,discount,charge,total);return true;
    }
}
