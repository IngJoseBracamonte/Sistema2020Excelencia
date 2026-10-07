using SistemaSatHospitalario.Core.Domain.Enums;
namespace SistemaSatHospitalario.Core.Domain.Constants
{
    /// <summary>
    /// IDs fijos del catálogo UnidadesMedida (3FN).
    /// Deben coincidir con el seed de la migración EF y con el enum legacy UnidadMedida.
    /// </summary>
    public static class UnidadMedidaConstants
    {
        public const int UnidadId = 1;
        public const int KgId = 2;
        public const int GramoId = 3;
        public const int DecigramoId = 4;
        public const int MiligramoId = 5;
        public const int LitroId = 6;
        public const int MililitroId = 7;

        /// <summary>Mapea el enum legacy al ID del catálogo.</summary>
        public static int FromEnum(Enums.UnidadMedidaEnum unidad) => (int)unidad;

        /// <summary>Mapea el ID del catálogo al enum legacy.</summary>
        public static Enums.UnidadMedidaEnum ToEnum(int unidadId) => (Enums.UnidadMedidaEnum)unidadId;

        /// <summary>
        /// Parsea de forma segura cualquier código, símbolo, nombre o alias a UnidadMedidaEnum.
        /// Si no se reconoce o es nulo, retorna UnidadMedidaEnum.UNIDAD (1) de forma predeterminada,
        /// garantizando la integridad de llave foránea en base de datos.
        /// </summary>
        public static Enums.UnidadMedidaEnum ParseToEnum(string? input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return Enums.UnidadMedidaEnum.UNIDAD;

            var normalized = input.Trim().ToUpperInvariant();
            return normalized switch
            {
                "UNIDAD" or "UND" or "UNIDADES" or "U" or "PZA" or "PIEZA" or "PIEZAS" or "CAJA" or "CAJAS" or "FRASCO" or "FRASCOS" or "AMPOLLA" or "AMPOLLAS" or "BLISTER" => Enums.UnidadMedidaEnum.UNIDAD,
                "KG" or "KILOGRAMO" or "KILOGRAMOS" or "KILO" or "KILOS" => Enums.UnidadMedidaEnum.KG,
                "G" or "GRAMO" or "GRAMOS" or "GR" or "GRS" => Enums.UnidadMedidaEnum.G,
                "DG" or "DECIGRAMO" or "DECIGRAMOS" => Enums.UnidadMedidaEnum.DG,
                "MG" or "MILIGRAMO" or "MILIGRAMOS" => Enums.UnidadMedidaEnum.MG,
                "L" or "LITRO" or "LITROS" or "LT" or "LTS" => Enums.UnidadMedidaEnum.L,
                "ML" or "MILILITRO" or "MILILITROS" or "CC" => Enums.UnidadMedidaEnum.ML,
                _ => Enum.TryParse<Enums.UnidadMedidaEnum>(normalized, true, out var parsed) && parsed != 0 
                    ? parsed 
                    : Enums.UnidadMedidaEnum.UNIDAD
            };
        }

        /// <summary>Mapea el código de texto (varchar legacy o símbolo) al ID del catálogo.</summary>
        public static int FromCodigo(string? codigo) => (int)ParseToEnum(codigo);

        /// <summary>Mapea el ID del catálogo al código de texto (alias legacy).</summary>
        public static string ToCodigo(int unidadId) => unidadId switch
        {
            KgId => "KG",
            GramoId => "G",
            DecigramoId => "DG",
            MiligramoId => "MG",
            LitroId => "L",
            MililitroId => "ML",
            _ => "UNIDAD"
        };

        /// <summary>Indica si el texto de la unidad corresponde a una unidad entera indivisible (UNIDAD, UND, PIEZA, etc.).</summary>
        public static bool EsUnidadEntera(string? unidadMedida)
        {
            if (string.IsNullOrWhiteSpace(unidadMedida)) return false;
            return ParseToEnum(unidadMedida) == Enums.UnidadMedidaEnum.UNIDAD;
        }

        /// <summary>Indica si el enum de unidad corresponde a UNIDAD indivisible.</summary>
        public static bool EsUnidadEntera(Enums.UnidadMedidaEnum unidad) => unidad == Enums.UnidadMedidaEnum.UNIDAD;
    }
}
