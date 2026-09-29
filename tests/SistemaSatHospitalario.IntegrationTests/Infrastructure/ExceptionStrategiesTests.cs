using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SistemaSatHospitalario.WebAPI.Infrastructure;
using SistemaSatHospitalario.WebAPI.Infrastructure.Exceptions;
using SistemaSatHospitalario.WebAPI.Infrastructure.Exceptions.Strategies;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Infrastructure
{
    public class ExceptionStrategiesTests
    {
        [Fact]
        public async Task DomainValidationExceptionStrategy_Should_Handle_InvalidOperationException_As_400BadRequest()
        {
            // Arrange (AAA)
            var strategy = new DomainValidationExceptionStrategy(NullLogger<DomainValidationExceptionStrategy>.Instance);
            var ex = new InvalidOperationException("La cama de destino ya está ocupada por otro paciente.");
            var context = new DefaultHttpContext();
            context.Response.Body = new MemoryStream();

            // Act
            var canHandle = strategy.CanHandle(ex);
            await strategy.HandleAsync(context, ex, CancellationToken.None);

            // Assert
            Assert.True(canHandle);
            Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);

            context.Response.Body.Seek(0, SeekOrigin.Begin);
            var json = await JsonDocument.ParseAsync(context.Response.Body);
            Assert.Equal("La cama de destino ya está ocupada por otro paciente.", json.RootElement.GetProperty("message").GetString());
            Assert.Equal("ReglaNegocio", json.RootElement.GetProperty("tipoError").GetString());
        }

        [Fact]
        public void DomainValidationExceptionStrategy_Should_Ignore_Linq_SequenceContainsNoElements()
        {
            // Arrange
            var strategy = new DomainValidationExceptionStrategy(NullLogger<DomainValidationExceptionStrategy>.Instance);
            var ex = new InvalidOperationException("Sequence contains no elements");

            // Act & Assert
            Assert.False(strategy.CanHandle(ex));
        }

        [Fact]
        public async Task ArgumentValidationExceptionStrategy_Should_Handle_ArgumentException_As_400BadRequest()
        {
            // Arrange
            var strategy = new ArgumentValidationExceptionStrategy(NullLogger<ArgumentValidationExceptionStrategy>.Instance);
            var ex = new ArgumentException("El identificador del paciente no puede estar vacío.");
            var context = new DefaultHttpContext();
            context.Response.Body = new MemoryStream();

            // Act
            var canHandle = strategy.CanHandle(ex);
            await strategy.HandleAsync(context, ex, CancellationToken.None);

            // Assert
            Assert.True(canHandle);
            Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);

            context.Response.Body.Seek(0, SeekOrigin.Begin);
            var json = await JsonDocument.ParseAsync(context.Response.Body);
            Assert.Equal("ParametroInvalido", json.RootElement.GetProperty("tipoError").GetString());
        }

        [Fact]
        public async Task NotFoundExceptionStrategy_Should_Handle_KeyNotFoundException_As_404NotFound()
        {
            // Arrange
            var strategy = new NotFoundExceptionStrategy(NullLogger<NotFoundExceptionStrategy>.Instance);
            var ex = new System.Collections.Generic.KeyNotFoundException("Orden quirúrgica no encontrada en el sistema.");
            var context = new DefaultHttpContext();
            context.Response.Body = new MemoryStream();

            // Act
            var canHandle = strategy.CanHandle(ex);
            await strategy.HandleAsync(context, ex, CancellationToken.None);

            // Assert
            Assert.True(canHandle);
            Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);

            context.Response.Body.Seek(0, SeekOrigin.Begin);
            var json = await JsonDocument.ParseAsync(context.Response.Body);
            Assert.Equal("NoEncontrado", json.RootElement.GetProperty("tipoError").GetString());
        }

        [Fact]
        public async Task ConcurrencyExceptionStrategy_Should_Handle_DbUpdateConcurrencyException_As_409Conflict()
        {
            // Arrange
            var strategy = new ConcurrencyExceptionStrategy(NullLogger<ConcurrencyExceptionStrategy>.Instance);
            var ex = new DbUpdateConcurrencyException("Concurrencia detectada en la entidad");
            var context = new DefaultHttpContext();
            context.Response.Body = new MemoryStream();

            // Act
            var canHandle = strategy.CanHandle(ex);
            await strategy.HandleAsync(context, ex, CancellationToken.None);

            // Assert
            Assert.True(canHandle);
            Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);

            context.Response.Body.Seek(0, SeekOrigin.Begin);
            var json = await JsonDocument.ParseAsync(context.Response.Body);
            Assert.Equal("Concurrencia", json.RootElement.GetProperty("tipoError").GetString());
        }

        [Fact]
        public async Task DbIntegrityExceptionStrategy_Should_Handle_DbUpdateException_As_400BadRequest()
        {
            // Arrange
            var strategy = new DbIntegrityExceptionStrategy(NullLogger<DbIntegrityExceptionStrategy>.Instance);
            var innerEx = new Exception("Duplicate entry 'REF-123' for key 'PRIMARY'");
            var ex = new DbUpdateException("Error de BD", innerEx);
            var context = new DefaultHttpContext();
            context.Response.Body = new MemoryStream();

            // Act
            var canHandle = strategy.CanHandle(ex);
            await strategy.HandleAsync(context, ex, CancellationToken.None);

            // Assert
            Assert.True(canHandle);
            Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);

            context.Response.Body.Seek(0, SeekOrigin.Begin);
            var json = await JsonDocument.ParseAsync(context.Response.Body);
            Assert.Equal("IntegridadBaseDatos", json.RootElement.GetProperty("tipoError").GetString());
        }

        [Fact]
        public async Task GlobalExceptionHandler_Dispatcher_Should_Dispatch_To_Matching_Strategy()
        {
            // Arrange
            var domainStrategy = new DomainValidationExceptionStrategy(NullLogger<DomainValidationExceptionStrategy>.Instance);
            var fallback = new DummyFallbackStrategy();
            var dispatcher = new GlobalExceptionHandler(new[] { domainStrategy }, fallback);

            var context = new DefaultHttpContext();
            context.Response.Body = new MemoryStream();
            var ex = new InvalidOperationException("Prueba dispatcher");

            // Act
            var handled = await dispatcher.TryHandleAsync(context, ex, CancellationToken.None);

            // Assert
            Assert.True(handled);
            Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
            Assert.False(fallback.WasCalled);
        }

        [Fact]
        public async Task GlobalExceptionHandler_Dispatcher_Should_Fallback_When_No_Strategy_Matches()
        {
            // Arrange
            var domainStrategy = new DomainValidationExceptionStrategy(NullLogger<DomainValidationExceptionStrategy>.Instance);
            var fallback = new DummyFallbackStrategy();
            var dispatcher = new GlobalExceptionHandler(new[] { domainStrategy }, fallback);

            var context = new DefaultHttpContext();
            var ex = new Exception("Unhandled crash");

            // Act
            var handled = await dispatcher.TryHandleAsync(context, ex, CancellationToken.None);

            // Assert
            Assert.True(handled);
            Assert.True(fallback.WasCalled);
        }

        private class DummyFallbackStrategy : IFallbackSystemErrorStrategy
        {
            public bool WasCalled { get; private set; }

            public Task HandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
            {
                WasCalled = true;
                httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
                return Task.CompletedTask;
            }
        }
    }
}
