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
using Microsoft.AspNetCore.Identity;

namespace Kian.Authorization.Business.Login.CommandHandlers;

public class LoginCommandHandler : IRequestHandler<LoginCommand, Result<LoginResultViewModel>>
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IUserService _userService;
    private readonly IRoleService _roleService;
    private readonly ITokenStoreService _tokenStoreService;
    private readonly IAntiForgeryCookieService _antiForgeryCookie;
    private readonly ITokenFactoryService _factoryService;

    public LoginCommandHandler(IUnitOfWork unitOfWork,
    IUserService userService,
    IRoleService roleService,
    ITokenStoreService tokenStoreService,
    IAntiForgeryCookieService antiForgeryCookie,
    ITokenFactoryService factoryService)
    {
        _unitOfWork = unitOfWork;
        _userService = userService;
        _roleService = roleService;
        _tokenStoreService = tokenStoreService;
        _antiForgeryCookie = antiForgeryCookie;
        _factoryService = factoryService;
    }

    public async Task<Result<LoginResultViewModel>> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        if (request.model is null || string.IsNullOrWhiteSpace(request.model.Username) || string.IsNullOrWhiteSpace(request.model.Password))
            return Result.Failure<LoginResultViewModel>(AuthError.Login);
        var user=await _userService.FindUserAsync(request.model.Username);
        if (user is null || !user.IsActive || user.IsDeleted || string.IsNullOrWhiteSpace(user.PasswordHashed))
        {
            return Result.Failure<LoginResultViewModel>(AuthError.Login);
        }
        //verify password
        var passwordHasher=new PasswordHasher<object>();
        var resultPassword=passwordHasher.VerifyHashedPassword(user,user.PasswordHashed,request.model.Password);
        
        if(resultPassword==PasswordVerificationResult.Failed)
        {
            return Result.Failure<LoginResultViewModel>(AuthError.Login);
        }

        var userDtoes=new UserDto
        {
            Id=user.Id,
            UserName=user.Username,
            DisplayName=user.DisplayName,
            SerialNumber=user.SerialNumber,
            UserPhoto=user.UserPhoto
        };
        //Find role with user
        var findRoles=await _roleService.FindUserRolesAsync(user.Id);
        var roleDtoes=new List<RoleDto>();
        if(findRoles.Any())
        {
            foreach(var item in findRoles)
            {
                roleDtoes.Add(new RoleDto{Id=item.Id,RoleName=item.RoleName});
            }
        }
        //Create JWt Token
         var result=await _factoryService.CreateJwtTokensAsync(userDtoes,roleDtoes.ToArray());
         await _tokenStoreService.AddUserTokenAsync(user,result.RefreshTokenSerial,result.AccessToken,
         refreshTokenSourceSerial:null);
         await _unitOfWork.SaveChangesAsync(cancellationToken);

         _antiForgeryCookie.RegenerateAntiForgeryCookies(result.Claims);

         
         var userResult=new LoginResultViewModel
         {
            Username=user.Username,
            RoleNames=findRoles.Select(x=>x.RoleName).ToArray(),
            DisplayName=user.DisplayName,
            UserPhoto=user.UserPhoto,
            AccessToken=result.AccessToken,
            RefreshToken=result.RefreshToken
         };

        return Result.Success(userResult);

    }
}
