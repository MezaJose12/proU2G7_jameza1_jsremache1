namespace MoldeMVC_Core.Models
{
    // Codigos que ya existen en la coleccion "catalogos" (campo tipo + codigo).
    // No se agregan codigos nuevos: la base de datos no se modifica.
    public static class TiposCatalogo
    {
        public const string EstadoAeronave = "EstadoAeronave";
        public const string EstadoAsignacion = "EstadoAsignacion";
        public const string EstadoCheckIn = "EstadoCheckIn";
        public const string EstadoCompra = "EstadoCompra";
        public const string EstadoComprobante = "EstadoComprobante";
        public const string EstadoItinerario = "EstadoItinerario";
        public const string EstadoPago = "EstadoPago";
        public const string EstadoReserva = "EstadoReserva";
        public const string EstadoVuelo = "EstadoVuelo";
        public const string MarcaTarjeta = "MarcaTarjeta";
        public const string MetodoPago = "MetodoPago";
        public const string Moneda = "Moneda";
        public const string TipoComprobante = "TipoComprobante";
        public const string TipoDocumentoIdentidad = "TipoDocumentoIdentidad";
    }

    public static class EstadosAeronave
    {
        public const string Disponible = "DISPONIBLE";
        public const string NoDisponible = "NO_DISPONIBLE";
    }

    public static class EstadosVuelo
    {
        public const string Programado = "PROGRAMADO";
        public const string Confirmado = "CONFIRMADO";
        public const string Completado = "COMPLETADO";
        public const string Cancelado = "CANCELADO";

        // Estados en los que un vuelo puede venderse (DP-02)
        public static readonly string[] Vendibles = { Programado, Confirmado };
    }

    public static class EstadosReserva
    {
        public const string Pendiente = "PENDIENTE";
        public const string Confirmada = "CONFIRMADA";
        public const string Cancelada = "CANCELADA";
        public const string Expirada = "EXPIRADA";
    }

    public static class EstadosAsignacion
    {
        public const string Pendiente = "PENDIENTE";     // ocupa (morado)
        public const string Confirmada = "CONFIRMADA";   // ocupa (rojo)
        public const string Cancelada = "CANCELADA";     // libera (verde)
        public const string Liberada = "LIBERADA";       // libera (verde)

        public static readonly string[] Ocupan = { Pendiente, Confirmada };
    }

    public static class EstadosCompra
    {
        public const string Pendiente = "PENDIENTE";
        public const string Pagada = "PAGADA";
        public const string Anulada = "ANULADA";
    }

    public static class EstadosPago
    {
        public const string Pendiente = "PENDIENTE";
        public const string Aprobado = "APROBADO";
        public const string Rechazado = "RECHAZADO";
        public const string Reversado = "REVERSADO";
    }

    public static class EstadosComprobante
    {
        public const string Emitido = "EMITIDO";
        public const string Anulado = "ANULADO";
    }

    public static class TiposComprobante
    {
        public const string Confirmacion = "CONFIRMACION";
        public const string Factura = "FACTURA";           // comprobante de venta academico (DP-05)
        public const string NotaCredito = "NOTA_CREDITO";  // reembolso simulado (DP-08)
    }

    public static class EstadosCheckIn
    {
        public const string Completado = "COMPLETADO";
        public const string Anulado = "ANULADO";
    }

    public static class EstadosItinerario
    {
        public const string Activo = "ACTIVO";
        public const string Inactivo = "INACTIVO";
    }

    public static class TiposDocumento
    {
        public const string Cedula = "CEDULA";
        public const string Pasaporte = "PASAPORTE";
    }
}
