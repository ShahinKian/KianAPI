using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Business.Login.Commands;
using Kian.Authorization.Business.Login.Models;
using Kian.Authorization.Business.Services;
using Kian.Core;
using Kian.Core.DataAccess;
using Kian.Core.Domain.Dtos;
using Kian.Core.Services.Token;
using MediatR;

namespace Kian.Authorization.Business.Login.CommandHandlers;

public class RefreshTokenCommandHandler : IRequestHandler<RefreshTokenCommand, Result<RefreshTokenViewModel>>
{
    private readonly ITokenStoreService _tokenStoreService;
    private readonly IUserService _userService;
    private readonly IRoleService _roleService;
    private readonly ITokenFactoryService _tokenFactoryService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAntiForgeryCookieService _antiForgeryCookie;

    public RefreshTokenCommandHandler(
    ITokenStoreService tokenStoreService,
    IUserService userService,
    IRoleService roleService,
    ITokenFactoryService tokenFactoryService,
    IUnitOfWork unitOfWork,
    IAntiForgeryCookieService antiForgeryCookie)
    {
        _tokenStoreService = tokenStoreService;
        _userService = userService;
        _roleService = roleService;
        _tokenFactoryService = tokenFactoryService;
        _unitOfWork = unitOfWork;
        _antiForgeryCookie = antiForgeryCookie;
    }

    public async Task<Result<RefreshTokenViewModel>> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        if(request.model?.RefreshToken is null) return Result.Failure<RefreshTokenViewModel>(AuthError.NullModel("اطلاعات ارسالی نمی تواند خالی باشد"));
        var refreshTokenValue=request.model.RefreshToken;

        if(string.IsNullOrWhiteSpace(refreshTokenValue))
        {
            return Result.Failure<RefreshTokenViewModel>(AuthError.NullModel("refreshToken تنظیم نشده است"));
        }
        var token=await _tokenStoreService.FindTokenAsync(refreshTokenValue);


        if (token is null)
        {
            return Result.Failure<RefreshTokenViewModel>(AuthError.NotAccess);
        }

        var resultUser=await _userService.FindUserAsync(token.UserId);
        if (resultUser is null || !resultUser.IsActive || resultUser.IsDeleted)
        {
            return Result.Failure<RefreshTokenViewModel>(AuthError.NotAccess);
        }
        var userDtoes=new UserDto
        {
            Id=resultUser.Id,
            UserName=resultUser.Username,
            DisplayName=resultUser.DisplayName,
            SerialNumber=resultUser.SerialNumber,
            UserPhoto=resultUser.UserPhoto
        };

        var resultRoles=await _roleService.FindUserRolesAsync(token.UserId);
        var roleDtoes=new List<RoleDto>();
        if(resultRoles.Any())
        {
            foreach(var item in resultRoles)
            {
                roleDtoes.Add(new RoleDto{Id=item.Id,RoleName=item.RoleName});
            }
        }
        var result=await _tokenFactoryService.CreateJwtTokensAsync(userDtoes,roleDtoes.ToArray());

        await _tokenStoreService.AddUserTokenAsync(token.User,result.RefreshTokenSerial,
        result.AccessToken,_tokenFactoryService.GetRefreshTokenSerial(refreshTokenValue));        
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        
        _antiForgeryCookie.RegenerateAntiForgeryCookies(result.Claims);

         var resultToken=new RefreshTokenViewModel
         {
            AccessToken=result.AccessToken,
            RefreshToken=result.RefreshToken
         };

         return Result.Success(resultToken);
    }
}
