#nullable enable
using Kian.Core.Globalization;
internal static class MoneyFixtures
{
    public static void Run()
    {
        static void Check(bool ok){if(!ok)throw new InvalidOperationException("Money policy fixture failed.");}
        Check(MoneyPolicy.Valid("EUR",10.25m));
        Check(!MoneyPolicy.Valid("EUR",10.251m));
        Check(MoneyPolicy.Valid("JPY",1200m));
        Check(!MoneyPolicy.Valid("JPY",1200.1m));
        Check(MoneyPolicy.Valid("KWD",1.234m));
        Check(!MoneyPolicy.Valid("KWD",1.2345m));
        Check(!MoneyPolicy.Valid("XXX",1m));
        Check(!MoneyPolicy.Valid("EUR",-1m));
        Check(!MoneyPolicy.Valid("EUR",1000000000000000m));
        Console.WriteLine("Money policy fixtures passed.");
    }
}
