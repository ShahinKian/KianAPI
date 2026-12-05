#nullable enable
using System.Globalization;

namespace Kian.Core.Globalization;

public sealed record ApiMessage(string Code,int Status,string Message,string Culture);

public static class ApiMessageCatalog
{
    private sealed record Entry(int Status,string[] Text);
    private static readonly string[] Languages=["en","fa","de","ar","fr","tr"];
    private static readonly Dictionary<string,Entry> Entries=new(StringComparer.Ordinal)
    {
        ["invalid_request"]=new(400,["The request contains invalid values.","مقادیر درخواست نامعتبر است.","Die Anfrage enthält ungültige Werte.","تحتوي الطلبات على قيم غير صالحة.","La demande contient des valeurs non valides.","İstek geçersiz değerler içeriyor."]),
        ["not_found"]=new(404,["The requested resource was not found.","منبع درخواستی یافت نشد.","Die angeforderte Ressource wurde nicht gefunden.","لم يتم العثور على المورد المطلوب.","La ressource demandée est introuvable.","İstenen kaynak bulunamadı."]),
        ["conflict"]=new(409,["The resource could not be saved in its current state.","ذخیره منبع در وضعیت فعلی امکان‌پذیر نیست.","Die Ressource kann im aktuellen Zustand nicht gespeichert werden.","لا يمكن حفظ المورد في حالته الحالية.","La ressource ne peut pas être enregistrée dans son état actuel.","Kaynak mevcut durumunda kaydedilemiyor."]),
        ["version_conflict"]=new(409,["The resource has changed. Reload it and try again.","اطلاعات تغییر کرده است. دوباره بارگذاری و تلاش کنید.","Die Ressource wurde geändert. Laden Sie sie erneut und versuchen Sie es noch einmal.","تم تغيير المورد. أعد تحميله وحاول مرة أخرى.","La ressource a changé. Rechargez-la puis réessayez.","Kaynak değişti. Yeniden yükleyip tekrar deneyin."]),
        ["culture_not_enabled"]=new(400,["This language is not enabled for the tenant.","این زبان برای مشتری فعال نیست.","Diese Sprache ist für den Mandanten nicht aktiviert.","هذه اللغة غير مفعلة لهذا المستأجر.","Cette langue n’est pas activée pour ce client.","Bu dil kiracı için etkin değil."]),
        ["content_draft_required"]=new(409,["Content must be in draft status.","محتوا باید در وضعیت پیش‌نویس باشد.","Der Inhalt muss sich im Entwurfsstatus befinden.","يجب أن يكون المحتوى في حالة المسودة.","Le contenu doit être à l’état de brouillon.","İçerik taslak durumunda olmalıdır."]),
        ["translation_limit"]=new(409,["The translation limit has been reached.","سقف تعداد ترجمه‌ها تکمیل شده است.","Die maximale Anzahl an Übersetzungen wurde erreicht.","تم بلوغ الحد الأقصى للترجمات.","La limite de traductions a été atteinte.","Çeviri sınırına ulaşıldı."]),
    };
    public static ApiMessage Resolve(string code,CultureInfo culture)
    {
        if(!Entries.TryGetValue(code,out var entry)) throw new ArgumentOutOfRangeException(nameof(code));
        var index=Array.IndexOf(Languages,culture.TwoLetterISOLanguageName);
        if(index<0) index=0;
        return new ApiMessage(code,entry.Status,entry.Text[index],Languages[index]);
    }
}
