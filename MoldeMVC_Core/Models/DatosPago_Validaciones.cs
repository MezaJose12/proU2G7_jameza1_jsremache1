using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace MoldeMVC_Core.Models
{
    // Validaciones de formato del pago simulado (pantalla 11) - RF-051.
    // Las reglas que dependen del catalogo de marcas (longitudes) siguen en PagoService.
    [ModelMetadataType(typeof(DatosPagoMetadatos))]
    public partial class DatosPago
    {
    }

    internal sealed class DatosPagoMetadatos
    {
        [Display(Name = "Método de pago")]
        [Required(ErrorMessage = "Seleccione el método de pago.")]
        public string MetodoPago { get; set; } = "";

        [Display(Name = "Marca de tarjeta")]
        [Required(ErrorMessage = "Seleccione la marca de la tarjeta.")]
        public string MarcaTarjeta { get; set; } = "";

        [Display(Name = "Número de tarjeta (ficticio)")]
        [Required(ErrorMessage = "Ingrese el número de tarjeta de prueba.")]
        public string NumeroTarjeta { get; set; } = "";

        [Display(Name = "Vencimiento (MM/AA)")]
        [Required(ErrorMessage = "Ingrese el vencimiento.")]
        [RegularExpression(@"^(0[1-9]|1[0-2])\/\d{2}$", ErrorMessage = "Use el formato MM/AA.")]
        public string Vencimiento { get; set; } = "";

        [Display(Name = "Código de seguridad")]
        [Required(ErrorMessage = "Ingrese el código de seguridad.")]
        public string CodigoSeguridad { get; set; } = "";

        [Display(Name = "Nombre del titular")]
        [Required(ErrorMessage = "Ingrese el nombre del titular.")]
        [StringLength(80, MinimumLength = 3, ErrorMessage = "El nombre debe tener entre 3 y 80 caracteres.")]
        public string NombreTitular { get; set; } = "";
    }
}
