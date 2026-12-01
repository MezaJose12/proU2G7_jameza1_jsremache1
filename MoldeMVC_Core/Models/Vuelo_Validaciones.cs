using System.ComponentModel.DataAnnotations;

namespace MoldeMVC_Core.Models
{
    // Anotaciones de presentacion del documento Vuelo (coleccion vuelos)
    public partial class Vuelo
    {
        [Display(Name = "Fecha")]
        public DateTime fechaOperacion { get; set; } = default!;

        [Display(Name = "Estado")]
        public string estado { get; set; } = default!;
    }
}
