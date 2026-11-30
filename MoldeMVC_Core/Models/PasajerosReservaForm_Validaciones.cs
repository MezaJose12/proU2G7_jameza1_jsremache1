using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace MoldeMVC_Core.Models
{
    // Validaciones del formulario de pasajeros de la reserva (pantallas 9 y 10)
    [ModelMetadataType(typeof(PasajerosReservaFormMetadatos))]
    public partial class PasajerosReservaForm : IValidatableObject
    {
        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Pasajeros.Count == 0 || Pasajeros.Count > 7)
            {
                yield return new ValidationResult("La reserva debe tener entre 1 y 7 pasajeros.");
                yield break;
            }

            // Cada pasajero debe traer un asiento por cada tramo de la reserva
            var tramos = (Clave ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Length;
            if (Pasajeros.Any(p => ContarAsientos(p.Asientos) != tramos))
                yield return new ValidationResult("La selección de asientos no es válida. Vuelva a elegirlos.");

            // RF-017: el mismo documento no puede repetirse en la reserva
            var repetidos = Pasajeros
                .GroupBy(p => (Normalizar(p.Datos.TipoDocumento), Normalizar(p.Datos.NumeroDocumento)))
                .Any(g => g.Count() > 1);
            if (repetidos)
                yield return new ValidationResult("El mismo pasajero aparece dos veces en la reserva.");
        }

        private static string Normalizar(string? texto) => (texto ?? "").Trim().ToUpperInvariant();

        private static int ContarAsientos(string? csv) =>
            (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Count(x => int.TryParse(x, out var n) && n > 0);
    }

    internal sealed class PasajerosReservaFormMetadatos
    {
        [Display(Name = "Cliente titular")]
        public string? UsuarioClienteId { get; set; }
    }
}
