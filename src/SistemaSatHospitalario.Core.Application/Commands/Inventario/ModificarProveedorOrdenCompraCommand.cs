using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Commands.Inventario;

public class ModificarProveedorOrdenCompraCommand : IRequest<bool>
{
    public Guid OrdenCompraId { get; set; }
    public Guid NuevoProveedorId { get; set; }
    public string? Motivo { get; set; }
    public string? UsuarioNombre { get; set; }
}

public class ModificarProveedorOrdenCompraCommandHandler : IRequestHandler<ModificarProveedorOrdenCompraCommand, bool>
{
    private readonly IApplicationDbContext _context;

    public ModificarProveedorOrdenCompraCommandHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<bool> Handle(ModificarProveedorOrdenCompraCommand request, CancellationToken cancellationToken)
    {
        var orden = await _context.OrdenesCompraInventario
            .Include(o => o.Proveedor)
            .FirstOrDefaultAsync(o => o.Id == request.OrdenCompraId, cancellationToken);

        if (orden == null) return false;

        var nuevoProveedor = await _context.Proveedores
            .FirstOrDefaultAsync(p => p.Id == request.NuevoProveedorId, cancellationToken);

        if (nuevoProveedor == null)
            throw new InvalidOperationException($"El proveedor especificado no existe.");

        orden.ModificarProveedor(nuevoProveedor, request.Motivo, request.UsuarioNombre);

        await _context.SaveChangesAsync(cancellationToken);
        return true;
    }
}

