using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Domain.Entities;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Common;

using System.Threading;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.Core.Application.Common.Interfaces
{
    public interface IApplicationDbContext
    {
        DbSet<CajaDiaria> CajasDiarias { get; }
        DbSet<CajaDeclaracionMetodo> CajasDeclaracionesMetodos { get; }
        DbSet<ReciboFactura> RecibosFactura { get; }
        DbSet<DetallePago> DetallesPago { get; }
        DbSet<SeguroConvenio> SegurosConvenios { get; }
        DbSet<PacienteAdmision> PacientesAdmision { get; }
        DbSet<OrdenDeServicio> OrdenesDeServicio { get; }
        DbSet<OrdenRX> OrdenesRX { get; }
        DbSet<TurnoMedico> TurnosMedicos { get; }
        DbSet<IncidenciaHorario> IncidenciasHorario { get; }
        DbSet<RegistroAuditoriaIncidencia> RegistrosAuditoriaIncidencia { get; }
        DbSet<CuentaServicios> CuentasServicios { get; }
        DbSet<ResponsableIngreso> ResponsablesIngreso { get; }
        DbSet<DetalleServicioCuenta> DetallesServicioCuenta { get; }
        DbSet<CitaMedica> CitasMedicas { get; }
        DbSet<EstadoCitaMedica> EstadosCitaMedica { get; }
        DbSet<EstadoCaja> EstadosCaja { get; }
        DbSet<EstadoCuenta> EstadosCuenta { get; }
        DbSet<TipoIngreso> TiposIngreso { get; }
        DbSet<EstadoFiscal> EstadosFiscales { get; }
        DbSet<UnidadMedidaCatalogo> UnidadesMedida { get; }
        DbSet<Medico> Medicos { get; }
        DbSet<TasaCambio> TasaCambio { get; }
        DbSet<ServicioClinico> ServiciosClinicos { get; }
        DbSet<ReservaTemporal> ReservasTemporales { get; }
        DbSet<BloqueoHorario> BloqueosHorarios { get; }
        DbSet<PrecioServicioConvenio> PreciosServicioConvenio { get; }
        DbSet<CuentaPorCobrar> CuentasPorCobrar { get; }
        DbSet<LiquidacionLoteCxC> LiquidacionesLoteCxC { get; }
        DbSet<LiquidacionLoteInstrumento> LiquidacionesLoteInstrumentos { get; }
        DbSet<ConvenioTasaFija> ConveniosTasasFijas { get; }
        DbSet<CompromisoPago> CompromisosPago { get; }
        DbSet<MotivoAutorizacion> MotivosAutorizacion { get; }
        DbSet<ErrorTicket> ErrorTickets { get; }
        DbSet<Especialidad> Especialidades { get; }
        DbSet<ConfiguracionGeneral> ConfiguracionGeneral { get; }
        DbSet<ConvenioPerfilPrecio> ConvenioPerfilPrecios { get; }
        DbSet<LogAuditoriaPrecio> AuditLogsPrecios { get; }
        DbSet<AuditLog> AuditLogs { get; set; }
        DbSet<HorarioAtencionMedico> HorariosAtencionMedicos { get; }
        DbSet<ServicioSugerencia> ServiciosSugerencias { get; }
        DbSet<OrdenImagen> OrdenesImagenes { get; set; }
        DbSet<CatalogoMetodoPago> CatalogoMetodosPago { get; }
        DbSet<DocumentLog> DocumentLogs { get; }
        DbSet<Notification> Notifications { get; }
        DbSet<HonorarioConfig> HonorariosConfig { get; }
        DbSet<LogAsignacionHonorario> LogsAsignacionHonorario { get; }
        DbSet<HonorariumMappingRule> HonorariumMappingRules { get; }
        DbSet<HonorarioMedicoServicio> HonorariosMedicosServicios { get; }
        DbSet<GarantiaItem> GarantiasItems { get; }
        DbSet<HistorialModificacionCuenta> HistorialModificacionCuentas { get; }
        DbSet<HistorialModificacionCuentaDetalle> HistorialModificacionCuentaDetalles { get; }
        DbSet<TriageEnfermeria> TriagesEnfermeria { get; }
        DbSet<ValoracionFisica> ValoracionesFisicas { get; }
        DbSet<Insumo> Insumos { get; }
        DbSet<CategoriaInsumo> CategoriasInsumo { get; }
        DbSet<PrincipioActivo> PrincipiosActivos { get; }
        DbSet<InsumoPrincipioActivo> InsumosPrincipiosActivos { get; }
        DbSet<ServicioInsumoReceta> ServiciosInsumoRecetas { get; }
        DbSet<ConsumoServicioRealizado> ConsumosServiciosRealizados { get; }
        DbSet<MovimientoInsumo> MovimientosInsumo { get; }
        DbSet<CierreInventario> CierresInventario { get; }
        DbSet<CierreInventarioDetalle> CierresInventarioDetalles { get; }
        DbSet<Sede> Sedes { get; }
        DbSet<AreaClinica> AreasClinicas { get; }
        DbSet<StockSede> StocksSedes { get; }
        DbSet<PedidoInterSede> PedidosInterSede { get; }
        DbSet<PedidoInterSedeDetalle> PedidosInterSedeDetalles { get; }
        DbSet<DetalleServicioMedicoResponsable> DetallesServicioMedicosResponsables { get; }
        DbSet<ServicioIncluidoArea> ServiciosIncluidosAreas { get; }
        DbSet<InsumoCirugiaPaciente> InsumosCirugiasPacientes { get; }
        DbSet<OrdenCirugia> OrdenesCirugia { get; }
        DbSet<CirugiaLog> CirugiaLogs { get; }
        DbSet<RequisitoCirugia> RequisitosCirugia { get; }
        DbSet<OrdenCirugiaRequisito> OrdenesCirugiaRequisitos { get; }
        DbSet<CirugiaObservacionHistorial> CirugiasObservacionesHistorial { get; }
        DbSet<CirugiaMedicoHonorario> CirugiasMedicosHonorarios { get; }
        DbSet<SolicitudInsumoCirugia> SolicitudesInsumosCirugia { get; }
        DbSet<TransferenciaReposicionStock> TransferenciasReposicionStock { get; }
        DbSet<OrdenCompraInventario> OrdenesCompraInventario { get; }
        DbSet<PagoProveedor> PagosProveedores { get; }
        DbSet<Proveedor> Proveedores { get; }

        Task<int> SaveChangesAsync(CancellationToken cancellationToken);
        Microsoft.EntityFrameworkCore.ChangeTracking.ChangeTracker ChangeTracker { get; }
        Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<TEntity> Entry<TEntity>(TEntity entity) where TEntity : class;
        Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken);
        Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade Database { get; }
    }
}
