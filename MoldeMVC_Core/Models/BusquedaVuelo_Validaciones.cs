using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Models
{
    // Validaciones del formulario de busqueda (pantallas 1, 5 y 6) - RF-009, RF-051
    [ModelMetadataType(typeof(BusquedaVueloMetadatos))]
    public partial class BusquedaVuelo : IValidatableObject
    {
        // Reglas que combinan varios campos: se ejecutan despues de las de cada propiedad
        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (!string.IsNullOrEmpty(Origen) && Origen == Destino)
                yield return new ValidationResult("El destino debe ser distinto del origen.", new[] { nameof(Destino) });

            var reloj = validationContext.GetService(typeof(IRelojOperacion)) as IRelojOperacion;
            var hoy = (reloj?.Ahora ?? DateTime.Today).Date;
            if (Fecha != null && Fecha.Value.Date < hoy)
                yield return new ValidationResult("La fecha de salida no puede ser anterior a hoy.", new[] { nameof(Fecha) });
        }
    }

    internal sealed class BusquedaVueloMetadatos
    {
        [Display(Name = "Origen")]
        [Required(ErrorMessage = "Seleccione el origen.")]
        public string? Origen { get; set; }

        [Display(Name = "Destino")]
        [Required(ErrorMessage = "Seleccione el destino.")]
        public string? Destino { get; set; }

        [Display(Name = "Fecha de salida")]
        [Required(ErrorMessage = "Seleccione la fecha de salida.")]
        [DataType(DataType.Date)]
        public DateTime? Fecha { get; set; }

        [Display(Name = "Pasajeros")]
        [Range(1, 7, ErrorMessage = "Puede viajar de 1 a 7 pasajeros.")]
        public int Pasajeros { get; set; }
    }
}
