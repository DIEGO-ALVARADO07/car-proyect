using System.Globalization;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Inventario.Ventas.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Ventas.Application;

public sealed record ArchivoPdf(byte[] Contenido, string Nombre);

/// <summary>RF-VEN-10: el detalle de la venta en PDF, para facturar a mano o entregárselo al cliente. Nunca lleva costos.</summary>
public sealed class DetalleVentaPdfHandler(ObtenerVentaHandler ventas, IVentasDbContext db, ITenantContext tenant, IGeneradorPdf pdf)
{
    /// <summary>RNF-LEG-04: la aplicación no factura electrónicamente y el documento no se debe confundir con una factura.</summary>
    public const string NoEsFactura = "Este documento no es una factura electrónica ni la reemplaza.";

    public async Task<Result<ArchivoPdf>> HandleAsync(Guid id, bool verTodas, CancellationToken ct)
    {
        var resultado = await ventas.HandleAsync(id, verTodas, verCostos: false, ct);
        if (!resultado.IsSuccess) return Result.Failure<ArchivoPdf>(resultado.Error!);
        var v = resultado.Value;
        var empresa = await db.Empresas.Where(e => e.Id == tenant.TenantId)
            .Select(e => new { e.NombreComercial, e.Nit, e.ZonaHoraria }).FirstAsync(ct);
        string Cuando(DateTimeOffset fecha) => FechaEmpresa.Local(fecha, empresa.ZonaHoraria).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        List<string> negocio = [empresa.NombreComercial];
        if (!string.IsNullOrWhiteSpace(empresa.Nit)) negocio.Add($"NIT {empresa.Nit}");

        var cliente = v.Cliente is { } c
            ? $"{c.Nombre} · {c.TipoDocumento.ToString().ToUpperInvariant()} {c.NumeroDocumento}" + (string.IsNullOrWhiteSpace(c.Telefono) ? "" : $" · Tel. {c.Telefono}")
            : "Consumidor final";
        List<(string, string)> datos =
        [
            ("Fecha", Cuando(v.Fecha)),
            ("Tipo", v.Tipo == TipoVenta.Credito ? "Crédito" : "Contado"),
            ("Cliente", cliente),
            ("Vendedor", $"{v.VendedorNombre} · {v.SucursalNombre}"),
        ];
        if (v.Pagos.Count > 0)
        {
            datos.Add((v.Tipo == TipoVenta.Credito ? "Cuota inicial" : "Pago", string.Join("; ", v.Pagos.Select(p =>
                $"{Exportacion.Texto(p.MetodoPago)} {Formato.Pesos(p.Valor)}" + (string.IsNullOrWhiteSpace(p.Referencia) ? "" : $" (ref. {p.Referencia})")))));
        }
        if (v.NumeroFacturaExterna is { } factura) datos.Add(("Factura n.º", factura));
        if (!string.IsNullOrWhiteSpace(v.Notas)) datos.Add(("Notas", v.Notas));

        List<string> avisos = [];
        if (v.Estado == EstadoVenta.Anulada) avisos.Add($"VENTA ANULADA. Motivo: {v.MotivoAnulacion}");
        avisos.AddRange(v.Devoluciones.Select(d => $"Devolución {d.Numero} del {Cuando(d.Fecha)} por {Formato.Pesos(d.Total)}."));

        List<(string, string)> totales = [("Subtotal", Formato.Pesos(v.Subtotal))];
        if (v.DescuentoTotal > 0) totales.Add(("Descuento", Formato.Pesos(-v.DescuentoTotal)));
        totales.Add(("Total", Formato.Pesos(v.Total)));

        var contenido = pdf.Documento(new DocumentoPdf(
            negocio, $"Detalle de la venta {v.Numero}", datos, avisos,
            [new("Referencia", 2), new("Descripción", 4), new("Cant.", 1, true), new("Valor unit.", 1.6, true), new("Descuento", 1.5, true), new("Subtotal", 1.6, true)],
            [.. v.Lineas.Select(l => (IReadOnlyList<string>)[l.Referencia, l.Descripcion, Cantidad(l.Cantidad),
                Formato.Pesos(l.PrecioUnitario), Formato.Pesos(l.Descuento), Formato.Pesos(l.Subtotal)])],
            totales, [NoEsFactura]));
        return Result.Success(new ArchivoPdf(contenido, $"venta-{v.Numero}.pdf"));
    }

    /// <summary>"1,5": sin ceros de más y con coma decimal, como los pesos.</summary>
    private static string Cantidad(decimal valor) => valor.ToString("0.###", CultureInfo.InvariantCulture).Replace('.', ',');
}
