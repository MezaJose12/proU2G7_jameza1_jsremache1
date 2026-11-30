using System.Globalization;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // DP-05: comprobantes academicos embebidos en compras.comprobantes[].
    // Numeracion propia por tipo, con el formato que ya usa la BD:
    // CONFIRMACION = CNF-000001, FACTURA = ACAD-000001, NOTA_CREDITO = NC-ACAD-000001.
    public class ComprobanteService
    {
        private readonly AerolineaMongoContext _db;
        private readonly SecuenciaService _secuencias;

        public ComprobanteService(AerolineaMongoContext db, SecuenciaService secuencias)
        {
            _db = db;
            _secuencias = secuencias;
        }

        // Emite un comprobante si la compra aun no tiene uno de ese tipo (idempotente).
        // Devuelve el numero del comprobante emitido o existente.
        public async Task<string> EmitirAsync(string compraId, string tipo, DateTime fecha)
        {
            var compra = await _db.Compras.Find(c => c._id == compraId).FirstAsync();
            var existente = compra.comprobantes.FirstOrDefault(c => c.tipo == tipo && c.estado == EstadosComprobante.Emitido);
            if (existente != null && tipo != TiposComprobante.NotaCredito) return existente.numero;

            // RG-12: el comprobante de venta solo se emite para compras PAGADA con pago aprobado
            if (tipo == TiposComprobante.Factura &&
                (compra.estado != EstadosCompra.Pagada || !compra.pagos.Any(p => p.estado == EstadosPago.Aprobado)))
                throw new InvalidOperationException("El comprobante de venta solo se emite para compras pagadas.");

            var (secuenciaNumero, prefijo) = tipo switch
            {
                TiposComprobante.Confirmacion => (Secuencias.NumeroConfirmacion, "CNF-"),
                TiposComprobante.Factura => (Secuencias.NumeroFactura, "ACAD-"),
                TiposComprobante.NotaCredito => (Secuencias.NumeroNotaCredito, "NC-ACAD-"),
                _ => throw new ArgumentException("Tipo de comprobante no soportado: " + tipo)
            };

            return await _secuencias.ConSiguienteAsync(secuenciaNumero, numero =>
                _secuencias.ConSiguienteAsync(Secuencias.Comprobante, async idSql =>
                {
                    var comprobante = new ComprobanteCompra
                    {
                        idSql = idSql,
                        tipo = tipo,
                        numero = prefijo + numero.ToString("D6", CultureInfo.InvariantCulture),
                        fechaEmision = fecha,
                        estado = EstadosComprobante.Emitido
                    };

                    // Se agrega solo si no se emitio otro del mismo tipo entre tanto (salvo notas de credito)
                    var filtro = Builders<Compra>.Filter.Eq(c => c._id, compraId);
                    if (tipo != TiposComprobante.NotaCredito)
                        filtro &= Builders<Compra>.Filter.Not(Builders<Compra>.Filter.ElemMatch(c => c.comprobantes,
                            x => x.tipo == tipo && x.estado == EstadosComprobante.Emitido));

                    var r = await _db.Compras.UpdateOneAsync(filtro, Builders<Compra>.Update.Push(c => c.comprobantes, comprobante));
                    if (r.ModifiedCount == 0)
                    {
                        var actual = await _db.Compras.Find(c => c._id == compraId).FirstAsync();
                        return actual.comprobantes.First(c => c.tipo == tipo && c.estado == EstadosComprobante.Emitido).numero;
                    }
                    return comprobante.numero;
                }));
        }

        public async Task<DatosEmisor?> EmisorAsync() =>
            await _db.DatosEmisor.Find(Builders<DatosEmisor>.Filter.Empty).FirstOrDefaultAsync();
    }
}
