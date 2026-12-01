using System.ComponentModel.DataAnnotations;

namespace MoldeMVC_Core.Models
{
    // Validaciones del formulario de pasajeros de la reserva (pantallas 9 y 10).
    // Las reglas que combinan varios campos se declaran sobre la clase: se ejecutan
    // despues de validar cada propiedad y su error se muestra en el resumen del formulario.
    [CustomValidation(typeof(PasajerosReservaForm), nameof(ValidarCantidad))]
    [CustomValidation(typeof(PasajerosReservaForm), nameof(ValidarAsientos))]
    [CustomValidation(typeof(PasajerosReservaForm), nameof(ValidarDocumentosUnicos))]
    public partial class PasajerosReservaForm
    {
        // Solo para el counter: cliente titular de la reserva (DP-13)
        [Display(Name = "Cliente titular")]
        public string? UsuarioClienteId { get; set; }

        // La reserva debe tener entre 1 y 7 pasajeros
        public static ValidationResult? ValidarCantidad(PasajerosReservaForm form, ValidationContext contexto)
        {
            if (!CantidadValida(form))
                return new ValidationResult("La reserva debe tener entre 1 y 7 pasajeros.");
            return ValidationResult.Success;
        }

        // Cada pasajero debe traer un asiento por cada tramo de la reserva
        public static ValidationResult? ValidarAsientos(PasajerosReservaForm form, ValidationContext contexto)
        {
            if (!CantidadValida(form)) return ValidationResult.Success;

            var tramos = (form.Clave ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Length;
            if (form.Pasajeros.Any(p => ContarAsientos(p.Asientos) != tramos))
                return new ValidationResult("La selección de asientos no es válida. Vuelva a elegirlos.");
            return ValidationResult.Success;
        }

        // RF-017: el mismo documento no puede repetirse en la reserva
        public static ValidationResult? ValidarDocumentosUnicos(PasajerosReservaForm form, ValidationContext contexto)
        {
            if (!CantidadValida(form)) return ValidationResult.Success;

            var repetidos = form.Pasajeros
                .GroupBy(p => (Normalizar(p.Datos.TipoDocumento), Normalizar(p.Datos.NumeroDocumento)))
                .Any(g => g.Count() > 1);
            if (repetidos)
                return new ValidationResult("El mismo pasajero aparece dos veces en la reserva.");
            return ValidationResult.Success;
        }

        private static bool CantidadValida(PasajerosReservaForm form) =>
            form.Pasajeros.Count >= 1 && form.Pasajeros.Count <= 7;

        private static string Normalizar(string? texto) => (texto ?? "").Trim().ToUpperInvariant();

        private static int ContarAsientos(string? csv) =>
            (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Count(x => int.TryParse(x, out var n) && n > 0);
    }
}
