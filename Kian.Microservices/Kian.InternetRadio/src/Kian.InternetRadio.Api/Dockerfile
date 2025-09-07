# فقط Runtime کافیه، دیگه نیازی به SDK نیست
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app

# خروجی publish لوکال رو کپی کن
COPY ./publish ./

# پورت سرویس
EXPOSE 5002

ENTRYPOINT ["dotnet", "Kian.InternetRadio.Api.dll"]docker build -t internetradio -f Dockerfile .
