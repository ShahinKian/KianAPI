#nullable enable
using Kian.Core.Globalization;
internal static class ChargeFixtures
{
    public static void Run()
    {
        static void Check(bool ok){if(!ok)throw new InvalidOperationException("Charge fixture failed.");}
        Check(ChargePolicy.TryCalculate("EUR",100,"Percent",10,20,out var a) && a.Total==108 && a.Tax==18 && a.Discount==10);
        Check(ChargePolicy.TryCalculate("EUR",0.05m,"Percent",10,0,out var b) && b.Discount==0.01m);
        Check(ChargePolicy.TryCalculate("JPY",105,"Percent",10,10,out var c) && c.Total==103 && c.Discount==11 && c.Tax==9);
        Check(!ChargePolicy.TryCalculate("EUR",10,"Fixed",11,0,out _));
        Check(!ChargePolicy.TryCalculate("EUR",10,"Percent",101,0,out _));
        Check(!ChargePolicy.TryCalculate("EUR",10,"None",0,-1,out _));
        Check(!ChargePolicy.TryCalculate("EUR",999999999999999m,"None",0,100,out _));
        Check(ChargePolicy.TryCalculate("EUR",10,"Percent",100,20,out var free) && free.Total==0);
        Console.WriteLine("Charge policy fixtures passed.");
    }
}
