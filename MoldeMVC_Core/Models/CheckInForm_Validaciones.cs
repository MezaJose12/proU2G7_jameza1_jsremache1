using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace MoldeMVC_Core.Models
{
    // Validaciones del formulario de check-in (pantalla 15)
    [ModelMetadataType(typeof(CheckInFormMetadatos))]
    public partial class CheckInForm
    {
    }

    internal sealed class CheckInFormMetadatos
    {
        [Display(Name = "Código de reserva")]
        [Required(ErrorMessage = "Ingrese el código de reserva.")]
        [RegularExpression(@"^[Rr][Vv]\d{8}$", ErrorMessage = "El código tiene el formato RV00000000.")]
        public string CodigoReserva { get; set; } = "";

        [Display(Name = "Número de documento")]
        [Required(ErrorMessage = "Ingrese el número de documento del pasajero.")]
        [StringLength(20, MinimumLength = 5, ErrorMessage = "El documento debe tener entre 5 y 20 caracteres.")]
        public string Documento { get; set; } = "";
    }
}
