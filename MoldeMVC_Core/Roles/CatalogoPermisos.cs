//******************** Catalogo de modulos, acciones y roles ********************
namespace MoldeMVC_Core.Roles
{
    public static class NombresRol
    {
        public const string SuperAdmin = "SuperAdmin";
        public const string Administrador = "Administrador";
        public const string Counter = "Counter";
        public const string Pasajero = "Pasajero";

        public static readonly string[] Todos =
            { SuperAdmin, Administrador, Counter, Pasajero };

        // Roles que un visitante puede elegir en el registro publico (sin privilegios elevados)
        public static readonly string[] Publicos = { Pasajero };

        // Roles que no se pueden editar ni eliminar desde el CRUD de roles
        public static readonly string[] Protegidos = Todos;
    }

    public static class CatalogoPermisos
    {
        public const string TipoClaim = "Permission";

        // Clave interna + nombre visible + controlador MVC (para el dashboard).
        // Un modulo por cada modelo de Models/ (datos en MongoDB).
        // Controlador = nombre SIN la palabra "Controller" (VueloController -> "Vuelo").
        // Si ese controlador aun no existe, ponga null: la tarjeta sale como "Proximamente".
        public static readonly (string Clave, string Nombre, string? Controlador)[] Modulos =
        {
            ("Vuelos",       "Vuelos",              "Vuelos"),
            ("Aeronaves",    "Aeronaves",           "Aeronaves"),
            ("Aeropuertos",  "Aeropuertos",         "Aeropuertos"),
            ("Rutas",        "Rutas",               "Rutas"),
            ("Itinerarios",  "Itinerarios y tramos","Itinerarios"),
            ("Asignaciones", "Asignaciones",        "Asignaciones"),
            ("Catalogos",    "Catalogos",           "Catalogos"),
            ("Pasajeros",    "Pasajeros",           "Pasajeros"),
            ("Reservas",     "Reservas",            "Reservas"),
            ("Compras",      "Compras",             "Reportes"),
            ("Usuarios",     "Usuarios (Identity)", "Usuarios")
        };

        public static readonly string[] Acciones = { "Ver", "Crear", "Actualizar", "Eliminar" };

        public static string Permiso(string modulo, string accion) => $"{modulo}.{accion}";

        // Permisos iniciales por rol (el SuperAdmin no necesita: tiene acceso total).
        // Son una PROPUESTA: el SuperAdmin los cambia luego desde el dashboard.
        public static readonly Dictionary<string, string[]> PorDefecto = new()
        {
            [NombresRol.Administrador] = new[]
            {
                "Vuelos.Ver","Vuelos.Crear","Vuelos.Actualizar","Vuelos.Eliminar",
                "Aeronaves.Ver","Aeronaves.Crear","Aeronaves.Actualizar","Aeronaves.Eliminar",
                "Aeropuertos.Ver","Aeropuertos.Crear","Aeropuertos.Actualizar","Aeropuertos.Eliminar",
                "Rutas.Ver","Rutas.Crear","Rutas.Actualizar","Rutas.Eliminar",
                "Itinerarios.Ver","Itinerarios.Crear","Itinerarios.Actualizar","Itinerarios.Eliminar",
                "Asignaciones.Ver","Asignaciones.Crear","Asignaciones.Actualizar","Asignaciones.Eliminar",
                "Catalogos.Ver","Catalogos.Crear","Catalogos.Actualizar",
                "Pasajeros.Ver","Pasajeros.Crear","Pasajeros.Actualizar","Pasajeros.Eliminar",
                "Reservas.Ver","Reservas.Actualizar",
                "Compras.Ver",
                "Usuarios.Ver","Usuarios.Actualizar"
            },
            [NombresRol.Counter] = new[]
            {
                "Vuelos.Ver","Aeropuertos.Ver","Rutas.Ver","Itinerarios.Ver","Catalogos.Ver",
                "Pasajeros.Ver","Pasajeros.Crear","Pasajeros.Actualizar",
                "Reservas.Ver","Reservas.Crear","Reservas.Actualizar",
                "Compras.Ver","Compras.Crear"
            },
            [NombresRol.Pasajero] = new[]
            {
                "Vuelos.Ver","Aeropuertos.Ver","Rutas.Ver","Itinerarios.Ver","Catalogos.Ver",
                "Reservas.Ver","Reservas.Crear",
                "Compras.Ver","Compras.Crear"
            }
        };
    }
}
//********************************************************************************
