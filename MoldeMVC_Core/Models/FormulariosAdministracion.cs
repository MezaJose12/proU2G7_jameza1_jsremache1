using System.ComponentModel.DataAnnotations;

namespace MoldeMVC_Core.Models
{
    // Formularios de los CRUD administrativos (lo que el usuario llena en Create/Edit).
    // Las validaciones de formato van aqui (cliente y servidor); las que consultan la BD
    // (duplicados, referencias, reglas de negocio) las hace cada controlador antes de escribir.

    public partial class AeropuertoForm
    {
        public string? _id { get; set; }

        [Display(Name = "Código IATA")]
        [Required(ErrorMessage = "Ingrese el código IATA.")]
        [RegularExpression(@"^[A-Za-z]{3}$", ErrorMessage = "El código IATA tiene exactamente 3 letras.")]
        public string codigoIATA { get; set; } = "";

        [Display(Name = "Nombre del aeropuerto")]
        [Required(ErrorMessage = "Ingrese el nombre.")]
        [StringLength(120, MinimumLength = 3, ErrorMessage = "El nombre debe tener entre 3 y 120 caracteres.")]
        public string nombre { get; set; } = "";

        [Display(Name = "Localidad")]
        [Required(ErrorMessage = "Ingrese la localidad.")]
        [StringLength(80, MinimumLength = 2, ErrorMessage = "La localidad debe tener entre 2 y 80 caracteres.")]
        public string localidad { get; set; } = "";

        [Display(Name = "Activo")]
        public bool activo { get; set; } = true;
    }

    public partial class RutaForm
    {
        public string? _id { get; set; }

        [Display(Name = "Aeropuerto de origen")]
        [Required(ErrorMessage = "Seleccione el origen.")]
        public string? origenId { get; set; }

        [Display(Name = "Aeropuerto de destino")]
        [Required(ErrorMessage = "Seleccione el destino.")]
        public string? destinoId { get; set; }

        // DP-04: los importes se guardan como enteros (USD)
        [Display(Name = "Tarifa referencial (USD)")]
        [Required(ErrorMessage = "Ingrese la tarifa.")]
        [Range(1, 10000, ErrorMessage = "La tarifa debe estar entre 1 y 10 000 USD.")]
        public int? tarifaReferencial { get; set; }

        [Display(Name = "Activa")]
        public bool activa { get; set; } = true;
    }

    public partial class FrecuenciaForm
    {
        [Required]
        public string rutaId { get; set; } = "";

        [Display(Name = "Día de la semana")]
        [Required(ErrorMessage = "Seleccione el día.")]
        [Range(1, 7, ErrorMessage = "Seleccione el día.")]
        public int? diaSemana { get; set; }

        [Display(Name = "Hora de salida")]
        [Required(ErrorMessage = "Ingrese la hora de salida.")]
        [DataType(DataType.Time)]
        public TimeSpan? horaSalida { get; set; }

        [Display(Name = "Hora de llegada")]
        [Required(ErrorMessage = "Ingrese la hora de llegada.")]
        [DataType(DataType.Time)]
        public TimeSpan? horaLlegada { get; set; }
    }

    public partial class AeronaveForm
    {
        public string? _id { get; set; }

        [Display(Name = "Matrícula")]
        [Required(ErrorMessage = "Ingrese la matrícula.")]
        [RegularExpression(@"^[A-Za-z0-9-]{3,10}$", ErrorMessage = "La matrícula tiene de 3 a 10 letras, números o guiones (ej. AV-04).")]
        public string matricula { get; set; } = "";

        [Display(Name = "Fabricante")]
        [Required(ErrorMessage = "Ingrese el fabricante.")]
        [StringLength(60, MinimumLength = 2, ErrorMessage = "El fabricante debe tener entre 2 y 60 caracteres.")]
        public string fabricante { get; set; } = "Embraer";

        [Display(Name = "Modelo")]
        [Required(ErrorMessage = "Ingrese el modelo.")]
        [StringLength(60, MinimumLength = 2, ErrorMessage = "El modelo debe tener entre 2 y 60 caracteres.")]
        public string modelo { get; set; } = "Phenom 300E";

        [Display(Name = "Estado")]
        [Required(ErrorMessage = "Seleccione el estado.")]
        public string estado { get; set; } = EstadosAeronave.Disponible;
    }

    public partial class ItinerarioForm
    {
        public string? _id { get; set; }

        [Display(Name = "Referencia")]
        [Required(ErrorMessage = "Ingrese la referencia.")]
        [RegularExpression(@"^[A-Za-z0-9-]{3,20}$", ErrorMessage = "Use de 3 a 20 letras, números o guiones (ej. IT-20261213).")]
        public string referencia { get; set; } = "";

        [Display(Name = "Nombre")]
        [Required(ErrorMessage = "Ingrese el nombre.")]
        [StringLength(120, MinimumLength = 3, ErrorMessage = "El nombre debe tener entre 3 y 120 caracteres.")]
        public string nombre { get; set; } = "";

        [Display(Name = "Estado")]
        [Required(ErrorMessage = "Seleccione el estado.")]
        public string estado { get; set; } = EstadosItinerario.Activo;

        // Vuelos de cada tramo, en orden (1 a 4). Los vacios se ignoran.
        [Display(Name = "Tramos")]
        public List<string?> tramos { get; set; } = new() { null, null, null, null };
    }

    public partial class CatalogoForm
    {
        public string? _id { get; set; }

        [Display(Name = "Tipo")]
        [Required(ErrorMessage = "Seleccione el tipo.")]
        public string tipo { get; set; } = "";

        [Display(Name = "Código")]
        [Required(ErrorMessage = "Ingrese el código.")]
        [RegularExpression(@"^[A-Za-z0-9_]{2,30}$", ErrorMessage = "Use de 2 a 30 letras, números o guion bajo, sin espacios.")]
        public string codigo { get; set; } = "";

        [Display(Name = "Descripción")]
        [Required(ErrorMessage = "Ingrese la descripción.")]
        [StringLength(120, MinimumLength = 2, ErrorMessage = "La descripción debe tener entre 2 y 120 caracteres.")]
        public string descripcion { get; set; } = "";

        [Display(Name = "Activo")]
        public bool activo { get; set; } = true;

        [Display(Name = "Longitud del número de tarjeta")]
        [Range(12, 19, ErrorMessage = "La longitud debe estar entre 12 y 19 dígitos.")]
        public int? longitudNumero { get; set; }

        [Display(Name = "Longitud del código de seguridad")]
        [Range(3, 4, ErrorMessage = "El código de seguridad tiene 3 o 4 dígitos.")]
        public int? longitudCodigoSeguridad { get; set; }

        [Display(Name = "Prefijos de referencia")]
        [RegularExpression(@"^\d+(-\d+)?(\s*,\s*\d+(-\d+)?)*$", ErrorMessage = "Escriba prefijos o rangos separados por comas (ej. 34, 37 o 51-55, 2221-2720).")]
        public string? prefijosReferencia { get; set; }
    }

    public partial class AsignacionForm
    {
        [Required]
        public string _id { get; set; } = "";

        [Display(Name = "Asiento")]
        [Required(ErrorMessage = "Seleccione el asiento.")]
        [Range(1, 7, ErrorMessage = "Seleccione un asiento válido.")]
        public int? numeroAsiento { get; set; }
    }

    public partial class UsuarioForm
    {
        public string? Id { get; set; }

        [Display(Name = "Nombre de usuario")]
        [Required(ErrorMessage = "Ingrese el nombre de usuario.")]
        [StringLength(30, MinimumLength = 3, ErrorMessage = "El usuario debe tener entre 3 y 30 caracteres.")]
        [RegularExpression(@"^[a-zA-Z0-9._-]+$", ErrorMessage = "Use solo letras, números, punto, guion o guion bajo, sin espacios.")]
        public string UserName { get; set; } = "";

        [Display(Name = "Correo electrónico")]
        [Required(ErrorMessage = "Ingrese el correo.")]
        [EmailAddress(ErrorMessage = "Ingrese un correo válido.")]
        [StringLength(100, ErrorMessage = "El correo no puede superar 100 caracteres.")]
        public string Email { get; set; } = "";

        // Solo al crear (en la edicion la contrasena no se cambia desde aqui)
        [Display(Name = "Contraseña")]
        [DataType(DataType.Password)]
        public string? Password { get; set; }

        [Display(Name = "Roles")]
        public List<string> Roles { get; set; } = new();
    }
}
