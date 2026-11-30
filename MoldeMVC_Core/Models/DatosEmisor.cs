using System.ComponentModel.DataAnnotations;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Coleccion "datosEmisor": un solo documento con los datos que aparecen en los comprobantes (DP-05).
    // Solo se lee; la aplicacion no lo modifica.
    [BsonIgnoreExtraElements]
    public class DatosEmisor
    {
        [Key]
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;
        public int idSql { get; set; }
        public string nombreComercial { get; set; } = default!;
        public string identificacion { get; set; } = default!;
        public string direccion { get; set; } = default!;
        public string? telefono { get; set; }
        public string? correo { get; set; }
        public string leyendaComprobante { get; set; } = default!;
    }
}
