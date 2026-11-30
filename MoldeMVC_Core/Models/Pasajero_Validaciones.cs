using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace MoldeMVC_Core.Models
{
    // Metadatos de presentacion del documento Pasajero (coleccion pasajeros)
    [ModelMetadataType(typeof(PasajeroMetadatos))]
    public partial class Pasajero
    {
    }

    internal sealed class PasajeroMetadatos
    {
        [Display(Name = "Número de documento")]
        public string numeroDocumento { get; set; } = "";

        [Display(Name = "Nombres")]
        public string nombres { get; set; } = "";

        [Display(Name = "Apellidos")]
        public string apellidos { get; set; } = "";

        [Display(Name = "Fecha de nacimiento")]
        public DateTime? fechaNacimiento { get; set; }

        [Display(Name = "Correo")]
        public string? correo { get; set; }

        [Display(Name = "Teléfono")]
        public string? telefono { get; set; }

        [Display(Name = "Fecha de registro")]
        public DateTime fechaRegistro { get; set; }
    }
}
