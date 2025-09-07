dotnet tool update --global dotnet-ef --version 9.0.1
dotnet tool restore
dotnet build
dotnet ef --verbose --startup-project ../Kian.Authorization.Api/ database update --context AuthDbContext
pause