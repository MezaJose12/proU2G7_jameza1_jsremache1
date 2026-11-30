using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace MoldeMVC_Core.Models
{
    // Validaciones del formulario de creacion/edicion de vuelos
    [ModelMetadataType(typeof(VueloFormMetadatos))]
    public partial class VueloForm
    {
    }

    internal sealed class VueloFormMetadatos
    {
        [Display(Name = "Frecuencia (ruta, día y horario)")]
        [Required(ErrorMessage = "Seleccione una frecuencia.")]
        public int? frecuenciaIdSql { get; set; }

        [Display(Name = "Fecha de operación")]
        [Required(ErrorMessage = "La fecha es obligatoria.")]
        [DataType(DataType.Date)]
        public DateTime? fechaOperacion { get; set; }

        [Display(Name = "Aeronave")]
        public string? aeronaveId { get; set; }

        [Display(Name = "Estado")]
        [Required(ErrorMessage = "Seleccione el estado.")]
        public string estado { get; set; } = "";
    }
}
