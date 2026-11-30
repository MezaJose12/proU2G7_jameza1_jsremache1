namespace MoldeMVC_Core.Models
{
    // Datos del formulario de pago simulado (pantalla 11). Nunca se guardan completos.
    public partial class DatosPago
    {
        public string MetodoPago { get; set; } = "";

        public string MarcaTarjeta { get; set; } = "";

        public string NumeroTarjeta { get; set; } = "";

        public string Vencimiento { get; set; } = "";

        public string CodigoSeguridad { get; set; } = "";

        public string NombreTitular { get; set; } = "";
    }
}
