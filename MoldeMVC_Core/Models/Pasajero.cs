using System.ComponentModel.DataAnnotations;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    [BsonIgnoreExtraElements]
    public partial class Pasajero
    {
        [Key]
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;
        public int idSql { get; set; } = default!;
        public TipoDocumento tipoDocumento { get; set; } = default!;

    }

    [BsonIgnoreExtraElements]
    public class TipoDocumento
    {
        public string codigo { get; set; } = default!;
        public string descripcion { get; set; } = default!;
    }
}

