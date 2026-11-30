namespace MoldeMVC_Core.Models
{
    // Datos de un pasajero que llegan desde un formulario (pantalla 9)
    public partial class DatosPasajero
    {
        public string TipoDocumento { get; set; } = TiposDocumento.Cedula;

        public string NumeroDocumento { get; set; } = "";

        public string Nombres { get; set; } = "";

        public string Apellidos { get; set; } = "";

        public DateTime? FechaNacimiento { get; set; }

        public string? Correo { get; set; }

        public string? Telefono { get; set; }
    }
}
