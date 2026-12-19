using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>RF-CAJ-05/06, RF-CAL-01 a 04 y RF-COM-07: gastos y calendario de pagos del negocio.</summary>
public sealed class CalendarioTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateOnly Hoy => DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public async Task Gastos_CategoriasPorDefectoYElGastoEnEfectivoSaleDeLaCaja()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        using var vendedor = await ClienteVendedorAsync(empresa);

        var categorias = await CategoriasAsync(dueno);
        Assert.Contains(categorias, c => c.Nombre == "Arriendo");
        Assert.Contains(categorias, c => c.Nombre == "Compras a proveedores");
        var transporte = categorias.Single(c => c.Nombre == "Transporte").Id;

        // RF-CAJ-06: las categorías las maneja el Dueño y no se repiten.
        var deVendedor = await vendedor.PostAsJsonAsync("/api/v1/gastos/categorias", new { nombre = "Publicidad" }, Ct);
        var creada = await dueno.PostAsJsonAsync("/api/v1/gastos/categorias", new { nombre = "Publicidad" }, Ct);
        var repetida = await dueno.PostAsJsonAsync("/api/v1/gastos/categorias", new { nombre = "Publicidad" }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, deVendedor.StatusCode);
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
        await AssertProblemaAsync(repetida, HttpStatusCode.Conflict, "categoria_gasto.nombre_en_uso");

        // En efectivo sale de la caja abierta y del arqueo; no más de lo que hay.
        var sinCaja = await vendedor.PostAsJsonAsync("/api/v1/gastos", Gasto(transporte, 10_000m, "efectivo"), Ct);
        await AssertProblemaAsync(sinCaja, HttpStatusCode.Conflict, "caja.sin_sesion");
        await AbrirCajaAsync(vendedor, 100_000m);
        var gasto = await GastoAsync(vendedor, Gasto(transporte, 30_000m, "efectivo"));
        var excede = await vendedor.PostAsJsonAsync("/api/v1/gastos", Gasto(transporte, 200_000m, "efectivo"), Ct);
        Assert.NotNull(gasto.SesionCajaId);
        await AssertProblemaAsync(excede, HttpStatusCode.Conflict, "caja.efectivo_insuficiente");
        var caja = await vendedor.GetFromJsonAsync<SesionCajaDto>("/api/v1/caja/sesiones/actual", Ct);
        Assert.Equal(70_000m, caja!.EfectivoEsperado);
        Assert.Equal(-30_000m, caja.PorTipo.Single(t => t.Tipo == "gasto").Total);

        // Por transferencia no toca la caja (sale del banco) pero sí cuenta como gasto.
        var transferencia = await GastoAsync(dueno, Gasto(transporte, 50_000m, "transferencia"));
        Assert.Null(transferencia.SesionCajaId);

        var todos = await dueno.GetFromJsonAsync<GastosPaginaCalendarioDto>($"/api/v1/gastos?desde={Hoy.AddDays(-2):yyyy-MM-dd}", Ct);
        var suyos = await vendedor.GetFromJsonAsync<GastosPaginaCalendarioDto>("/api/v1/gastos", Ct);
        Assert.Equal((2, 80_000m), (todos!.TotalItems, todos.Total));
        Assert.Equal(30_000m, Assert.Single(suyos!.Items).Valor);
    }

    [Fact]
    public async Task ObligacionMensual_VenceElMismoDiaYSeAjustaUnaSolaOcurrencia()
    {
        using var client = await ClienteDuenoAsync();
        var arriendo = (await CategoriasAsync(client)).Single(c => c.Nombre == "Arriendo").Id;

        // Día 31: en febrero vence el último día del mes.
        var obligacion = await ObligacionAsync(client, new
        {
            nombre = "Arriendo del local", categoriaGastoId = arriendo, montoEstimado = 1_500_000m,
            frecuencia = "mensual", fechaInicio = "2027-01-31",
        });
        Assert.Equal(("recurrente", 31), (obligacion.Tipo, obligacion.DiaVencimiento!.Value));

        var febrero = await CalendarioAsync(client, "2027-02");
        var cuota = Assert.Single(febrero.Ocurrencias);
        Assert.Equal((new DateOnly(2027, 2, 28), 1_500_000m, "pendiente"), (cuota.FechaVencimiento, cuota.Monto, cuota.Estado));
        Assert.Equal(1_500_000m, febrero.TotalPendiente);

        // RF-CAL-03: la de marzo se mueve al 2 de abril y sube; las demás no cambian.
        var ajuste = await client.PutAsJsonAsync($"/api/v1/calendario/obligaciones/{obligacion.Id}/ocurrencias/2027-03-31",
            new { monto = 1_600_000m, fechaVencimiento = "2027-04-02" }, Ct);
        Assert.Equal(HttpStatusCode.OK, ajuste.StatusCode);
        Assert.Empty((await CalendarioAsync(client, "2027-03")).Ocurrencias);
        var abril = await CalendarioAsync(client, "2027-04");
        Assert.Equal(
            [(new DateOnly(2027, 4, 2), 1_600_000m, true), (new DateOnly(2027, 4, 30), 1_500_000m, false)],
            abril.Ocurrencias.Select(o => (o.FechaVencimiento, o.Monto, o.Ajustada)));

        var inexistente = await client.PutAsJsonAsync($"/api/v1/calendario/obligaciones/{obligacion.Id}/ocurrencias/2027-03-15",
            new { monto = 1m }, Ct);
        await AssertProblemaAsync(inexistente, HttpStatusCode.NotFound, "obligacion.ocurrencia_no_encontrada");

        // Semanal: cada 7 días desde el inicio; con fecha final no pasa de ella.
        var semanal = await ObligacionAsync(client, new
        {
            nombre = "Domicilios", categoriaGastoId = arriendo, montoEstimado = 20_000m,
            frecuencia = "semanal", fechaInicio = "2027-02-01", fechaFin = "2027-02-20",
        });
        var conSemanal = await CalendarioAsync(client, "2027-02");
        Assert.Equal([1, 8, 15], conSemanal.Ocurrencias.Where(o => o.ObligacionId == semanal.Id).Select(o => o.FechaVencimiento.Day));
    }

    [Fact]
    public async Task PagarOcurrencia_RegistraElGastoYNoSePagaDosVeces()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var client = await ClienteDuenoAsync(empresa);
        var servicios = (await CategoriasAsync(client)).Single(c => c.Nombre == "Servicios públicos").Id;
        var luz = await ObligacionAsync(client, new
        {
            nombre = "Energía", categoriaGastoId = servicios, montoEstimado = 300_000m, fechaInicio = Hoy.AddDays(-5),
        });
        var agua = await ObligacionAsync(client, new
        {
            nombre = "Acueducto", categoriaGastoId = servicios, montoEstimado = 90_000m, fechaInicio = Hoy.AddDays(10),
        });

        var proximos = await client.GetFromJsonAsync<CalendarioCalendarioDto>("/api/v1/calendario/proximos", Ct);
        var vencida = proximos!.Ocurrencias.Single(o => o.ObligacionId == luz.Id);
        Assert.Equal("vencido", vencida.Estado);
        Assert.InRange(vencida.DiasParaVencer, -6, -4);
        Assert.Equal((300_000m, 90_000m), (proximos.TotalVencido, proximos.TotalPendiente));

        // En efectivo desde la caja, sin caja abierta: no se paga ni queda gasto.
        var ruta = $"/api/v1/calendario/obligaciones/{luz.Id}/ocurrencias/{Hoy.AddDays(-5):yyyy-MM-dd}";
        var sinCaja = await client.PostAsJsonAsync($"{ruta}/pagar", new { metodoPago = "efectivo" }, Ct);
        await AssertProblemaAsync(sinCaja, HttpStatusCode.Conflict, "caja.sin_sesion");

        // RF-CAL-04: pagada por transferencia con el valor real del recibo.
        var pago = await client.PostAsJsonAsync($"{ruta}/pagar", new { metodoPago = "transferencia", montoPagado = 312_400m }, Ct);
        var pagada = (await pago.Content.ReadFromJsonAsync<OcurrenciaCalendarioDto>(Ct))!;
        Assert.Equal(("pagado", (decimal?)312_400m), (pagada.Estado, pagada.MontoPagado));
        var gasto = await client.GetFromJsonAsync<GastoCalendarioDto>($"/api/v1/gastos/{pagada.GastoId}", Ct);
        Assert.Equal(("Servicios públicos", 312_400m, "transferencia"), (gasto!.CategoriaNombre, gasto.Valor, gasto.MetodoPago));

        var otraVez = await client.PostAsJsonAsync($"{ruta}/pagar", new { metodoPago = "transferencia" }, Ct);
        await AssertProblemaAsync(otraVez, HttpStatusCode.Conflict, "obligacion.estado");

        var omitida = await client.PostAsync($"/api/v1/calendario/obligaciones/{agua.Id}/ocurrencias/{Hoy.AddDays(10):yyyy-MM-dd}/omitir", null, Ct);
        Assert.Equal("omitido", (await omitida.Content.ReadFromJsonAsync<OcurrenciaCalendarioDto>(Ct))!.Estado);
        Assert.Empty((await client.GetFromJsonAsync<CalendarioCalendarioDto>("/api/v1/calendario/proximos", Ct))!.Ocurrencias);
    }

    [Fact]
    public async Task RecepcionConfirmada_AgendaElPagoDeLaFactura()
    {
        using var client = await ClienteDuenoAsync();
        var proveedor = await CatalogoTests.CrearProveedorAsync(client, "Distribuidora Norte", "NOR");
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia = "CAL-1", nombre = "Filtro", precioVenta = 20_000m, costo = 10_000m });

        var creada = await client.PostAsJsonAsync("/api/v1/compras/recepciones", new
        {
            proveedorId = proveedor, numeroFacturaProveedor = "F-9",
            lineas = new[] { new { productoId = producto.Id, cantidad = 4m, costoUnitario = 11_000m } },
        }, Ct);
        var recepcion = await creada.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var confirmada = await client.PostAsync($"/api/v1/compras/recepciones/{recepcion.GetProperty("id").GetGuid()}/confirmar", null, Ct);
        var vence = (await confirmada.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("fechaVencimientoPago").GetString();

        var obligaciones = await client.GetFromJsonAsync<List<ObligacionCalendarioDto>>($"/api/v1/calendario/obligaciones?proveedorId={proveedor}", Ct);
        var factura = Assert.Single(obligaciones!);
        Assert.Equal(("Factura F-9 de Distribuidora Norte", 44_000m, "unica", "Compras a proveedores"),
            (factura.Nombre, factura.MontoEstimado, factura.Tipo, factura.CategoriaNombre));
        Assert.Equal(DateOnly.Parse(vence!, System.Globalization.CultureInfo.InvariantCulture), factura.ProximoVencimiento);
        Assert.NotNull(factura.RecepcionId);
    }

    [Fact]
    public async Task Calendario_ExigePermisosYAislaEmpresas()
    {
        var a = await fixture.CrearEmpresaAsync("Empresa A", Ct);
        var b = await fixture.CrearEmpresaAsync("Empresa B", Ct);
        using var duenoA = await ClienteDuenoAsync(a);
        var categoria = (await CategoriasAsync(duenoA)).First().Id;
        var obligacion = await ObligacionAsync(duenoA, new
        {
            nombre = "Nómina", categoriaGastoId = categoria, montoEstimado = 2_000_000m, frecuencia = "quincenal", fechaInicio = "2027-01-15",
        });

        // El vendedor ve el calendario (calendario.ver) pero no lo cambia.
        using var vendedor = await ClienteVendedorAsync(a);
        Assert.Equal(HttpStatusCode.OK, (await vendedor.GetAsync("/api/v1/calendario?mes=2027-01", Ct)).StatusCode);
        var crear = await vendedor.PostAsJsonAsync("/api/v1/calendario/obligaciones",
            new { nombre = "X", categoriaGastoId = categoria, montoEstimado = 1m, fechaInicio = "2027-01-01" }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, crear.StatusCode);
        var mesMalo = await duenoA.GetAsync("/api/v1/calendario?mes=enero", Ct);
        await AssertProblemaAsync(mesMalo, HttpStatusCode.BadRequest, "calendario.rango");

        using var duenoB = await ClienteDuenoAsync(b);
        Assert.Equal(HttpStatusCode.NotFound, (await duenoB.GetAsync($"/api/v1/calendario/obligaciones/{obligacion.Id}", Ct)).StatusCode);
        Assert.Empty((await CalendarioAsync(duenoB, "2027-01")).Ocurrencias);
        var ajena = await duenoB.PostAsJsonAsync("/api/v1/calendario/obligaciones",
            new { nombre = "X", categoriaGastoId = categoria, montoEstimado = 1m, fechaInicio = "2027-01-01" }, Ct);
        await AssertProblemaAsync(ajena, HttpStatusCode.BadRequest, "obligacion.categoria");

        await using var db = fixture.CrearCalendarioDbContextApp(new TenantContextSistema(b.TenantId));
        Assert.Empty(await db.Obligaciones.IgnoreQueryFilters().ToListAsync(Ct));
        foreach (var sql in new[] { "DELETE FROM obligaciones", "DELETE FROM gastos" })
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql, Ct));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }
    }

    [Fact]
    public async Task Gastos_LasCategoriasComunesAparecenAunqueAntesSeHayaCreadoOtra()
    {
        // Una compra a crédito o el Dueño pueden crear una categoría antes de abrir Gastos por primera vez.
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var creada = await dueno.PostAsJsonAsync("/api/v1/gastos/categorias", new { nombre = "Publicidad" }, Ct);
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);

        var categorias = await CategoriasAsync(dueno);

        Assert.Contains(categorias, c => c.Nombre == "Publicidad");
        Assert.Contains(categorias, c => c.Nombre == "Arriendo");
        Assert.Contains(categorias, c => c.Nombre == "Compras a proveedores");
        // Una segunda consulta no las vuelve a crear.
        Assert.Equal(categorias.Count, (await CategoriasAsync(dueno)).Count);
    }

    // ---------- Ayudas ----------

    private static object Gasto(Guid categoriaGastoId, decimal valor, string metodoPago) =>
        new { categoriaGastoId, descripcion = "Gasto de prueba", valor, metodoPago };

    private static async Task<List<CategoriaGastoCalendarioDto>> CategoriasAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<CategoriaGastoCalendarioDto>>("/api/v1/gastos/categorias", Ct))!;

    private static async Task<GastoCalendarioDto> GastoAsync(HttpClient client, object gasto)
    {
        var response = await client.PostAsJsonAsync("/api/v1/gastos", gasto, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<GastoCalendarioDto>(Ct))!;
    }

    private static async Task<ObligacionCalendarioDto> ObligacionAsync(HttpClient client, object obligacion)
    {
        var response = await client.PostAsJsonAsync("/api/v1/calendario/obligaciones", obligacion, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<ObligacionCalendarioDto>(Ct))!;
    }

    private static async Task<CalendarioCalendarioDto> CalendarioAsync(HttpClient client, string mes) =>
        (await client.GetFromJsonAsync<CalendarioCalendarioDto>($"/api/v1/calendario?mes={mes}", Ct))!;

    private static async Task AbrirCajaAsync(HttpClient client, decimal monto)
    {
        var response = await client.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = monto }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba? empresa = null)
    {
        empresa ??= await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var tokens = await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    private async Task<HttpClient> ClienteVendedorAsync(EmpresaPrueba empresa)
    {
        var email = await fixture.CrearVendedorAsync(empresa, Ct);
        var tokens = await fixture.LoginAsync(email, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        var cuerpo = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == estado, $"{response.StatusCode}: {cuerpo}");
        Assert.Equal(codigo, JsonDocument.Parse(cuerpo).RootElement.GetProperty("code").GetString());
    }
}

// DTOs de prueba: solo las propiedades que las pruebas leen.

public sealed record CategoriaGastoCalendarioDto(Guid Id, string Nombre, bool Activa);

public sealed record GastoCalendarioDto(Guid Id, string CategoriaNombre, Guid? SesionCajaId, decimal Valor, string MetodoPago);

public sealed record GastosPaginaCalendarioDto(List<GastoCalendarioDto> Items, int TotalItems, decimal Total);

public sealed record ObligacionCalendarioDto(
    Guid Id, string Nombre, string CategoriaNombre, Guid? RecepcionId, decimal MontoEstimado, string Tipo, int? DiaVencimiento,
    DateOnly? ProximoVencimiento);

public sealed record OcurrenciaCalendarioDto(
    Guid ObligacionId, DateOnly FechaVencimiento, decimal Monto, string Estado, bool Ajustada, decimal? MontoPagado, Guid? GastoId,
    int DiasParaVencer);

public sealed record CalendarioCalendarioDto(decimal TotalPendiente, decimal TotalVencido, decimal TotalPagado, List<OcurrenciaCalendarioDto> Ocurrencias);
