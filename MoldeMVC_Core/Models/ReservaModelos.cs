using Microsoft.AspNetCore.Mvc.Rendering;
using MoldeMVC_Core.Services;

namespace MoldeMVC_Core.Models
{
    // ======================= PANTALLAS 1, 5 y 6: BUSQUEDA =======================
    public partial class BusquedaVuelo
    {
        public string? Origen { get; set; }

        public string? Destino { get; set; }

        public DateTime? Fecha { get; set; }

        public int Pasajeros { get; set; } = 1;

        public List<SelectListItem> Aeropuertos { get; set; } = new();
        public List<RutaDisponible> Rutas { get; set; } = new();
        public List<ProductoViaje> Resultados { get; set; } = new();
        public bool Buscado { get; set; }
    }

    public class RutaDisponible
    {
        public string Origen { get; set; } = "";
        public string Destino { get; set; } = "";
        public string Texto { get; set; } = "";
        public string Dias { get; set; } = "";
        public decimal Tarifa { get; set; }
    }

    // ======================= PANTALLAS 7 y 8: ASIENTOS =======================
    public class SeleccionAsientos
    {
        public string Clave { get; set; } = "";       // ids de los vuelos separados por coma
        public int Pasajeros { get; set; } = 1;
        public ProductoViaje Producto { get; set; } = new();
        public List<TramoAsientos> Tramos { get; set; } = new();
        public bool PuedeSeleccionar { get; set; }
    }

    public class TramoAsientos
    {
        public int Indice { get; set; }
        public Vuelo Vuelo { get; set; } = default!;
        public List<AsientoVuelo> Asientos { get; set; } = new();
        public int Libres => Asientos.Count(a => !a.Ocupado);
    }

    // ======================= PANTALLAS 9 y 10: PASAJEROS Y REVISION =======================
    public partial class PasajerosReservaForm
    {
        public string Clave { get; set; } = "";
        public List<PasajeroReservaForm> Pasajeros { get; set; } = new();

        // Solo para el counter: cliente titular de la reserva (DP-13)
        public string? UsuarioClienteId { get; set; }

        // Datos para mostrar (no se reciben del navegador: el servidor los recalcula)
        public ProductoViaje? Producto { get; set; }
        public List<SelectListItem> TiposDocumento { get; set; } = new();
        public List<SelectListItem> Clientes { get; set; } = new();
        public decimal Total { get; set; }
        public bool EsCounter { get; set; }
    }

    public class PasajeroReservaForm
    {
        public DatosPasajero Datos { get; set; } = new();
        // Numeros de asiento por tramo, en el mismo orden que los vuelos de "Clave" (ej. "3,5")
        public string Asientos { get; set; } = "";
    }

    // ======================= PANTALLAS 13, 14 y 12: RESERVAS =======================
    public class ReservaResumen
    {
        public Reserva Reserva { get; set; } = default!;
        public string RutaTexto { get; set; } = "";
        public DateTime? Salida { get; set; }
        public int Pasajeros { get; set; }
        public decimal Total { get; set; }
        public string? EstadoCompra { get; set; }
    }

    public class ReservaDetalle
    {
        public Reserva Reserva { get; set; } = default!;
        public List<AsignacionDetalle> Asignaciones { get; set; } = new();
        public Compra? Compra { get; set; }
        public EvaluacionCancelacion? Cancelacion { get; set; }
        public decimal Total => Asignaciones.Sum(a => a.Asignacion.importeTramo);
        public bool PuedePagar { get; set; }
    }

    public class AsignacionDetalle
    {
        public Asignacion Asignacion { get; set; } = default!;
        public Pasajero? Pasajero { get; set; }
        public Vuelo? Vuelo { get; set; }
        public string CodigoAsiento { get; set; } = "";
    }

    // ======================= PANTALLA 11: PAGO =======================
    public class PagoReserva
    {
        public ReservaDetalle Detalle { get; set; } = new();
        public DatosPago Datos { get; set; } = new();
        public List<SelectListItem> Metodos { get; set; } = new();
        public List<SelectListItem> Marcas { get; set; } = new();
    }

    // ======================= PANTALLA 16: COMPROBANTES =======================
    public class ComprobanteVista
    {
        public Compra Compra { get; set; } = default!;
        public ComprobanteCompra Comprobante { get; set; } = default!;
        public Reserva Reserva { get; set; } = default!;
        public string TipoTexto => Comprobante.tipo switch
        {
            TiposComprobante.Confirmacion => "Confirmación de reserva",
            TiposComprobante.Factura => "Comprobante de venta académico",
            TiposComprobante.NotaCredito => "Nota de crédito académica",
            _ => Comprobante.tipo
        };
    }

    public class ComprobanteImpresion
    {
        public ComprobanteVista Vista { get; set; } = default!;
        public ReservaDetalle Detalle { get; set; } = default!;
        public DatosEmisor? Emisor { get; set; }
    }
}
