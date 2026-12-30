using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.WebAPI.Controllers.Admision;
using SistemaSatHospitalario.WebAPI.Infrastructure.Security;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class RevertirCheckOutCommandTests
    {
        [Fact]
        public void Constructor_Should_Use_System_When_AuditUser_Is_Null()
        {
            var command = new RevertirCheckOutCommand(Guid.NewGuid(), null!);

            Assert.Equal("Sistema", command.UsuarioReversion);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void Constructor_Should_Use_System_When_AuditUser_Is_Empty(string usuario)
        {
            var command = new RevertirCheckOutCommand(Guid.NewGuid(), usuario);

            Assert.Equal("Sistema", command.UsuarioReversion);
        }

        [Fact]
        public void Constructor_Should_Trim_AuditUser()
        {
            var command = new RevertirCheckOutCommand(Guid.NewGuid(), "  operador  ");

            Assert.Equal("operador", command.UsuarioReversion);
        }

        [Fact]
        public void GetUserName_Should_Use_System_When_Name_Claim_Is_Missing()
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()) },
                authenticationType: "Bearer"));

            Assert.Equal("Sistema", principal.GetUserName());
        }

        [Fact]
        public async Task Controller_Should_Use_NameIdentifier_When_Name_Is_Missing()
        {
            var userId = Guid.NewGuid().ToString();
            var result = await ExecuteAsUserAsync(new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, userId) },
                authenticationType: "Bearer")));

            Assert.IsType<OkObjectResult>(result.ActionResult);
            Assert.Equal(userId, result.UsuarioReversion);
        }

        [Fact]
        public async Task Controller_Should_Use_Email_When_Name_And_UserId_Are_Missing()
        {
            const string email = "cajero@hospital.test";
            var result = await ExecuteAsUserAsync(new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.Email, email) },
                authenticationType: "Bearer")));

            Assert.IsType<OkObjectResult>(result.ActionResult);
            Assert.Equal(email, result.UsuarioReversion);
        }

        [Fact]
        public async Task Controller_Should_Use_System_When_Authenticated_User_Has_No_Identity_Claims()
        {
            var result = await ExecuteAsUserAsync(new ClaimsPrincipal(new ClaimsIdentity(
                Array.Empty<Claim>(),
                authenticationType: "Bearer")));

            Assert.IsType<OkObjectResult>(result.ActionResult);
            Assert.Equal("Sistema", result.UsuarioReversion);
        }

        [Fact]
        public async Task Controller_Should_Prefer_Name_Claim_Over_Identifiers()
        {
            const string displayName = "Cajero Uno";
            var userId = Guid.NewGuid().ToString();
            var result = await ExecuteAsUserAsync(new ClaimsPrincipal(new ClaimsIdentity(
                new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, userId),
                    new Claim(ClaimTypes.Name, displayName)
                },
                authenticationType: "Bearer")));

            Assert.Equal(displayName, result.UsuarioReversion);
        }

        [Fact]
        public async Task Controller_Should_Use_Sub_When_NameIdentifier_Is_Missing()
        {
            const string subject = "external-subject-123";
            var result = await ExecuteAsUserAsync(new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(JwtRegisteredClaimNames.Sub, subject) },
                authenticationType: "Bearer")));

            Assert.Equal(subject, result.UsuarioReversion);
        }

        [Fact]
        public async Task Controller_Should_Use_Jwt_Email_When_Email_Claim_Is_Missing()
        {
            const string email = "jwt-cajero@hospital.test";
            var result = await ExecuteAsUserAsync(new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(JwtRegisteredClaimNames.Email, email) },
                authenticationType: "Bearer")));

            Assert.Equal(email, result.UsuarioReversion);
        }

        [Fact]
        public async Task Controller_Should_Reject_Anonymous_User()
        {
            var mediator = new Mock<IMediator>();
            var controller = CreateController(mediator, new ClaimsPrincipal(new ClaimsIdentity()));

            var result = await controller.RevertirCheckOut(
                new RevertirCheckOutCommand(Guid.NewGuid(), null!));

            Assert.IsType<UnauthorizedObjectResult>(result);
            mediator.Verify(
                m => m.Send(It.IsAny<RevertirCheckOutCommand>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        private static async Task<(IActionResult ActionResult, string UsuarioReversion)> ExecuteAsUserAsync(
            ClaimsPrincipal principal)
        {
            var mediator = new Mock<IMediator>();
            RevertirCheckOutCommand? captured = null;

            mediator
                .Setup(m => m.Send(It.IsAny<RevertirCheckOutCommand>(), It.IsAny<CancellationToken>()))
                .Callback<IRequest<bool>, CancellationToken>((request, _) =>
                    captured = request as RevertirCheckOutCommand)
                .ReturnsAsync(true);

            var controller = CreateController(mediator, principal);
            var result = await controller.RevertirCheckOut(
                new RevertirCheckOutCommand(Guid.NewGuid(), null!));

            Assert.NotNull(captured);
            return (result, captured!.UsuarioReversion);
        }

        private static BillingController CreateController(
            Mock<IMediator> mediator,
            ClaimsPrincipal principal)
        {
            var controller = new BillingController(mediator.Object, Mock.Of<IPdfService>());
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = principal }
            };

            return controller;
        }
    }
}
