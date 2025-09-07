Write-Host "Create Directory" -ForegroundColor Green

mkdir Kian.InternetRadio
cd Kian.InternetRadio
mkdir src


cd src

Write-Host "Adding Project" -ForegroundColor Green
dotnet new webapi -n Kian.InternetRadio.Api
dotnet new classlib -n Kian.InternetRadio.Business
dotnet new classlib -n Kian.InternetRadio.DataAccess
dotnet new classlib -n Kian.InternetRadio.Domain


Write-Host "Adding Project to Sln" -ForegroundColor Green
cd..
cd..
cd..





dotnet sln add Kian.Microservices/Kian.InternetRadio/src/Kian.InternetRadio.Api/Kian.InternetRadio.Api.csproj
dotnet sln add Kian.Microservices/Kian.InternetRadio/src/Kian.InternetRadio.Business/Kian.InternetRadio.Business.csproj
dotnet sln add Kian.Microservices/Kian.InternetRadio/src/Kian.InternetRadio.DataAccess/Kian.InternetRadio.DataAccess.csproj
dotnet sln add Kian.Microservices/Kian.InternetRadio/src/Kian.InternetRadio.Domain/Kian.InternetRadio.Domain.csproj


cd Kian.Microservices
cd Kian.InternetRadio
cd src

Write-Host "Adding Project Refrence" -ForegroundColor Green

cd Kian.InternetRadio.Api
dotnet add reference ../Kian.InternetRadio.Business/Kian.InternetRadio.Business.csproj


cd ../Kian.InternetRadio.DataAccess
dotnet add reference ../Kian.InternetRadio.Domain/Kian.InternetRadio.Domain.csproj



cd ../Kian.InternetRadio.Business
dotnet add reference ../Kian.InternetRadio.DataAccess/Kian.InternetRadio.DataAccess.csproj

cd ../Kian.InternetRadio.Domain
dotnet add reference ../../../../Kian.Infrastructure/Kian.Core/Kian.Core.csproj

cd..
cd..
cd..
cd..
Write-Host "dotnet restore" -ForegroundColor Green
dotnet restore

Write-Host "Finished" -ForegroundColor Green


