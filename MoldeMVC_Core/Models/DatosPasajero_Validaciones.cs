using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace MoldeMVC_Core.Models
{
    // Validaciones de formato de los datos de un pasajero (pantalla 9) - RF-024.
    // Las reglas que consultan la BD (catalogo de tipos de documento) siguen en PasajeroService.
    [ModelMetadataType(typeof(DatosPasajeroMetadatos))]
    public partial class DatosPasajero
    {
    }

    internal sealed class DatosPasajeroMetadatos
    {
        [Display(Name = "Tipo de documento")]
        [Required(ErrorMessage = "Seleccione el tipo de documento.")]
        public string TipoDocumento { get; set; } = "";

        [Display(Name = "Número de documento")]
        [Required(ErrorMessage = "Ingrese el número de documento.")]
        [StringLength(20, MinimumLength = 5, ErrorMessage = "El documento debe tener entre 5 y 20 caracteres.")]
        public string NumeroDocumento { get; set; } = "";

        [Display(Name = "Nombres")]
        [Required(ErrorMessage = "Ingrese los nombres.")]
        [StringLength(80, MinimumLength = 2, ErrorMessage = "Los nombres deben tener entre 2 y 80 caracteres.")]
        public string Nombres { get; set; } = "";

        [Display(Name = "Apellidos")]
        [Required(ErrorMessage = "Ingrese los apellidos.")]
        [StringLength(80, MinimumLength = 2, ErrorMessage = "Los apellidos deben tener entre 2 y 80 caracteres.")]
        public string Apellidos { get; set; } = "";

        [Display(Name = "Fecha de nacimiento")]
        [DataType(DataType.Date)]
        public DateTime? FechaNacimiento { get; set; }

        [Display(Name = "Correo")]
        [EmailAddress(ErrorMessage = "Ingrese un correo válido.")]
        public string? Correo { get; set; }

        [Display(Name = "Teléfono")]
        [RegularExpression(@"^0\d{9}$", ErrorMessage = "El teléfono debe tener 10 dígitos y empezar con 0.")]
        public string? Telefono { get; set; }
    }
}
