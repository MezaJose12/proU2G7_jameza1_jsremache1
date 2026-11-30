using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace MoldeMVC_Core.Models
{
    // Metadatos de presentacion del documento Vuelo (coleccion vuelos)
    [ModelMetadataType(typeof(VueloMetadatos))]
    public partial class Vuelo
    {
    }

    internal sealed class VueloMetadatos
    {
        [Display(Name = "Fecha")]
        public DateTime fechaOperacion { get; set; }

        [Display(Name = "Estado")]
        public string estado { get; set; } = "";
    }
}
