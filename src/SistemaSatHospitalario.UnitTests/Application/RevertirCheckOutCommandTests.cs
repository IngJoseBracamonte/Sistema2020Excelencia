using System;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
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
    }
}
