using System;
using System.Threading;
using System.Threading.Tasks;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Common.Interfaces
{
    public interface ICajaTurnoResolverService
    {
        Task<CajaDiaria> AbrirTurnoAsync(
            Guid usuarioId,
            string nombreUsuario,
            decimal montoInicialUsd,
            decimal montoInicialBs,
            Guid? sedeId,
            CancellationToken cancellationToken = default);

        Task<CajaDiaria> ObtenerOCrearTurnoVigenteAsync(
            Guid usuarioId,
            string nombreUsuario,
            Guid? sedeId,
            CancellationToken cancellationToken = default);
    }
}