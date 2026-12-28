using System;
using System.Threading;
using System.Threading.Tasks;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Common.Interfaces
{
    public interface ICajaTurnoResolverService
    {
        Task<CajaDiaria> ObtenerOCrearTurnoVigenteAsync(
            Guid usuarioId,
            string nombreUsuario,
            Guid? sedeId,
            CancellationToken cancellationToken = default);
    }
}