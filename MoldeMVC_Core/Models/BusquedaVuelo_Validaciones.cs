using System.ComponentModel.DataAnnotations;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Models
{
    // Validaciones del formulario de busqueda (pantallas 1, 5 y 6) - RF-009, RF-051
    public partial class BusquedaVuelo
    {
        [Display(Name = "Origen")]
        [Required(ErrorMessage = "Seleccione el origen.")]
        public string? Origen { get; set; }

        [Display(Name = "Destino")]
        [Required(ErrorMessage = "Seleccione el destino.")]
        [CustomValidation(typeof(BusquedaVuelo), nameof(ValidarDestino))]
        public string? Destino { get; set; }

        [Display(Name = "Fecha de salida")]
        [Required(ErrorMessage = "Seleccione la fecha de salida.")]
        [DataType(DataType.Date)]
        [CustomValidation(typeof(BusquedaVuelo), nameof(ValidarFecha))]
        public DateTime? Fecha { get; set; }

        [Display(Name = "Pasajeros")]
        [Range(1, 7, ErrorMessage = "Puede viajar de 1 a 7 pasajeros.")]
        public int Pasajeros { get; set; } = 1;

        // El destino debe ser distinto del origen
        public static ValidationResult? ValidarDestino(string? destino, ValidationContext contexto)
        {
            var busqueda = (BusquedaVuelo)contexto.ObjectInstance;
            if (!string.IsNullOrEmpty(destino) && destino == busqueda.Origen)
                return new ValidationResult("El destino debe ser distinto del origen.");
            return ValidationResult.Success;
        }

        // La fecha de salida no puede ser anterior a hoy (segun el reloj de la operacion)
        public static ValidationResult? ValidarFecha(DateTime? fecha, ValidationContext contexto)
        {
            var reloj = contexto.GetService(typeof(IRelojOperacion)) as IRelojOperacion;
            var hoy = (reloj?.Ahora ?? DateTime.Today).Date;
            if (fecha != null && fecha.Value.Date < hoy)
                return new ValidationResult("La fecha de salida no puede ser anterior a hoy.");
            return ValidationResult.Success;
        }
    }
}
