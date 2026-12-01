using System.ComponentModel.DataAnnotations;

namespace MoldeMVC_Core.Models
{
    // Anotaciones de presentacion del documento Pasajero (coleccion pasajeros)
    public partial class Pasajero
    {
        [Display(Name = "Número de documento")]
        public string numeroDocumento { get; set; } = default!;

        [Display(Name = "Nombres")]
        public string nombres { get; set; } = default!;

        [Display(Name = "Apellidos")]
        public string apellidos { get; set; } = default!;

        [Display(Name = "Fecha de nacimiento")]
        public DateTime? fechaNacimiento { get; set; }

        [Display(Name = "Correo")]
        public string? correo { get; set; }

        [Display(Name = "Teléfono")]
        public string? telefono { get; set; }

        [Display(Name = "Fecha de registro")]
        public DateTime fechaRegistro { get; set; } = default!;
    }
}
