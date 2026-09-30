namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class ConsolidadoGerenciaDto
    {
        public string Nombre { get; set; } = string.Empty;
        public int Pacientes { get; set; }
        public decimal Monto { get; set; }
        public int Criticos { get; set; }
    }
}
