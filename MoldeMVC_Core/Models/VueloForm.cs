namespace MoldeMVC_Core.Models
{
    // Lo que el usuario llena en Create/Edit. El controlador arma el Vuelo completo.
    public partial class VueloForm
    {
        public string? _id { get; set; }

        public int? frecuenciaIdSql { get; set; }

        public DateTime? fechaOperacion { get; set; }

        public string? aeronaveId { get; set; }

        public string estado { get; set; } = "PROGRAMADO";
    }
}

