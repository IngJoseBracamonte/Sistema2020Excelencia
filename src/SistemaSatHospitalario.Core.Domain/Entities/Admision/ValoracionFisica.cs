namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    public readonly record struct EscalaGlasgow(
        string EstadoConciencia,
        int GlasgowOcular,
        int GlasgowVerbal,
        int GlasgowMotor);

    public readonly record struct EvaluacionFisicaPrimaria(
        string ViaAerea,
        string Ventilacion,
        string Pulso,
        string PielMucosas,
        string LlenadoCapilar,
        string Pupilas);

    public readonly record struct InformacionClinicaAdicional(
        string? Alergias = null,
        string? AccesosVenosos = null,
        string? Pertenencias = null,
        string? AntecedentesMedicos = null);

    public class ValoracionFisica
    {
        public Guid Id { get; private set; }
        public Guid CuentaServicioId { get; private set; }
        
        // Signos Neurológicos (Escala de Glasgow)
        public string EstadoConciencia { get; private set; } // Alerta, Somnoliento, Estuporoso, Inconsciente
        public int GlasgowOcular { get; private set; }
        public int GlasgowVerbal { get; private set; }
        public int GlasgowMotor { get; private set; }

        // ✅ Propiedad calculada dinámica (Sin warnings, EF Core la ignora automáticamente)
        public int GlasgowTotal => GlasgowOcular + GlasgowVerbal + GlasgowMotor;
        
        // Evaluación Física Primaria
        public string ViaAerea { get; private set; } // Permeable, Obstruida, Con Apoyo Mecánico
        public string Ventilacion { get; private set; } // Normal, Taquipnea, Disnea, Apnea
        public string Pulso { get; private set; } // Rítmico, Arrítmico, Débil, Fuerte
        public string PielMucosas { get; private set; } // Normocoloreada, Pálida, Cianótica, Deshidratada
        public string LlenadoCapilar { get; private set; } // < 2 segundos, > 2 segundos
        public string Pupilas { get; private set; } // Isocóricas, Anisocóricas, Mióticas, Midriáticas
        
        // Información Clínica Adicional
        public string Alergias { get; private set; }
        public string AccesosVenosos { get; private set; }
        public string Pertenencias { get; private set; }
        public string AntecedentesMedicos { get; private set; }
        
        public DateTime FechaRegistro { get; private set; }

        // Auditoría e Identidad (3FN)
        public Guid? UsuarioRegistroId { get; private set; }
        public string? UsuarioRegistro { get; private set; } // Alias legacy opcional

        public virtual CuentaServicios CuentaServicio { get; private set; } = null!;

        protected ValoracionFisica() { }

        public ValoracionFisica(
            Guid cuentaServicioId, 
            EscalaGlasgow glasgow,
            EvaluacionFisicaPrimaria evaluacion,
            InformacionClinicaAdicional? info = null,
            Guid? usuarioRegistroId = null,
            string? usuarioRegistro = null)
        {
            Id = Guid.NewGuid();
            CuentaServicioId = cuentaServicioId;
            EstadoConciencia = glasgow.EstadoConciencia ?? throw new ArgumentNullException(nameof(glasgow));
            GlasgowOcular = glasgow.GlasgowOcular;
            GlasgowVerbal = glasgow.GlasgowVerbal;
            GlasgowMotor = glasgow.GlasgowMotor;
            ViaAerea = evaluacion.ViaAerea ?? throw new ArgumentNullException(nameof(evaluacion));
            Ventilacion = evaluacion.Ventilacion ?? throw new ArgumentNullException(nameof(evaluacion));
            Pulso = evaluacion.Pulso ?? throw new ArgumentNullException(nameof(evaluacion));
            PielMucosas = evaluacion.PielMucosas ?? throw new ArgumentNullException(nameof(evaluacion));
            LlenadoCapilar = evaluacion.LlenadoCapilar ?? throw new ArgumentNullException(nameof(evaluacion));
            Pupilas = evaluacion.Pupilas ?? throw new ArgumentNullException(nameof(evaluacion));
            Alergias = info?.Alergias ?? string.Empty;
            AccesosVenosos = info?.AccesosVenosos ?? string.Empty;
            Pertenencias = info?.Pertenencias ?? string.Empty;
            AntecedentesMedicos = info?.AntecedentesMedicos ?? string.Empty;
            UsuarioRegistroId = usuarioRegistroId ?? (Guid.TryParse(usuarioRegistro, out var parsed) ? parsed : (Guid?)null);
            UsuarioRegistro = usuarioRegistro;
            FechaRegistro = DateTime.UtcNow;
        }

        public void ActualizarDatos(
            EscalaGlasgow glasgow,
            EvaluacionFisicaPrimaria evaluacion,
            InformacionClinicaAdicional? info = null)
        {
            EstadoConciencia = glasgow.EstadoConciencia ?? throw new ArgumentNullException(nameof(glasgow));
            GlasgowOcular = glasgow.GlasgowOcular;
            GlasgowVerbal = glasgow.GlasgowVerbal;
            GlasgowMotor = glasgow.GlasgowMotor;
            ViaAerea = evaluacion.ViaAerea ?? throw new ArgumentNullException(nameof(evaluacion));
            Ventilacion = evaluacion.Ventilacion ?? throw new ArgumentNullException(nameof(evaluacion));
            Pulso = evaluacion.Pulso ?? throw new ArgumentNullException(nameof(evaluacion));
            PielMucosas = evaluacion.PielMucosas ?? throw new ArgumentNullException(nameof(evaluacion));
            LlenadoCapilar = evaluacion.LlenadoCapilar ?? throw new ArgumentNullException(nameof(evaluacion));
            Pupilas = evaluacion.Pupilas ?? throw new ArgumentNullException(nameof(evaluacion));
            Alergias = info?.Alergias ?? string.Empty;
            AccesosVenosos = info?.AccesosVenosos ?? string.Empty;
            Pertenencias = info?.Pertenencias ?? string.Empty;
            AntecedentesMedicos = info?.AntecedentesMedicos ?? string.Empty;
        }
    }
    }