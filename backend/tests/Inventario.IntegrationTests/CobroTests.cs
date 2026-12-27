using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Inventario.Notificaciones.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>RF-CAR-08, 10, 25 y 26: recargos por mora, condonación, agenda de cobro y comprobante del abono.</summary>
public sealed class CobroTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateOnly HoyBogota => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5)).DateTime);

    [Fact]
    public async Task RecargosPorMora_SeAplicanUnaVezPorMesYSeCondonanSiNoSeHanPagado()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        using var vendedor = await ClienteAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword);
        // 5 % de la cuota cada mes, después de 3 días de gracia.
        await PoliticaAsync(dueno, recargoTipo: "porcentaje_cuota", recargoValor: 5m, periodicidad: "mensual", diasGracia: 3);
        var credito = await CreditoAsync(dueno, "RM-1", 100_000m, "3001234567");

        // Cuotas de 50.000: la primera venció hace 40 días (recargos los días 4 y 34 después) y la segunda
        // hace 10 (recargo el día 4).
        await FijarVencimientosAsync(credito, HoyBogota.AddDays(-40));
        var planificador = fixture.Servicios.GetRequiredService<PlanificadorTareas>();
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, HoyBogota, Ct);
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, HoyBogota, Ct);

        var cargos = await CargosAsync(dueno, credito);
        Assert.Equal((3, 2), (cargos.Count, cargos.Count(c => c.CuotaNumero == 1)));
        Assert.All(cargos, c => Assert.Equal(("recargo_mora", 2_500m, "aplicado"), (c.Tipo, c.Valor, c.Estado)));
        Assert.Equal(107_500m, await SaldoAsync(dueno, credito));

        // RF-CAR-26: condonar con motivo (solo con permiso); baja del saldo. No se condona dos veces.
        var primero = cargos.Where(c => c.CuotaNumero == 1).MinBy(c => c.Fecha)!.Id;
        Assert.Equal(HttpStatusCode.Forbidden,
            (await vendedor.PostAsJsonAsync($"/api/v1/cartera/creditos/{credito}/cargos/{primero}/condonar", new { motivo = "x" }, Ct)).StatusCode);
        await AssertProblemaAsync(await dueno.PostAsJsonAsync($"/api/v1/cartera/creditos/{credito}/cargos/{primero}/condonar", new { motivo = "" }, Ct),
            HttpStatusCode.Conflict, "cargo.estado");
        var condonado = await dueno.PostAsJsonAsync($"/api/v1/cartera/creditos/{credito}/cargos/{primero}/condonar",
            new { motivo = "Cliente puntual de años" }, Ct);
        var cargo = (await condonado.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("cargos")
            .Deserialize<List<CargoPruebaDto>>(JsonSerializerOptions.Web)!.Single(k => k.Id == primero);
        Assert.Equal(("condonado", "Cliente puntual de años"), (cargo.Estado, cargo.Motivo));
        Assert.Equal(105_000m, await SaldoAsync(dueno, credito));
        await AssertProblemaAsync(await dueno.PostAsJsonAsync($"/api/v1/cartera/creditos/{credito}/cargos/{primero}/condonar",
            new { motivo = "Otra vez" }, Ct), HttpStatusCode.Conflict, "cargo.estado");

        // Pagada la cuota (con su recargo), el otro recargo ya no se condona.
        await AbonarAsync(dueno, credito, 52_500m);
        var segundo = cargos.Where(c => c.CuotaNumero == 1).MaxBy(c => c.Fecha)!.Id;
        await AssertProblemaAsync(await dueno.PostAsJsonAsync($"/api/v1/cartera/creditos/{credito}/cargos/{segundo}/condonar",
            new { motivo = "Tarde" }, Ct), HttpStatusCode.Conflict, "cargo.estado");
    }

    [Fact]
    public async Task AgendaYComprobante_PromesasDeHoyPrimeroYComprobanteParaWhatsApp()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        await PoliticaAsync(dueno, recargoTipo: "ninguno", recargoValor: 0m, periodicidad: "unico", diasGracia: 0);

        var vencido = await CreditoAsync(dueno, "AG-1", 80_000m, "3005551111");
        await FijarVencimientosAsync(vencido, HoyBogota.AddDays(-10));
        var conPromesa = await CreditoAsync(dueno, "AG-2", 60_000m, "3005552222");
        var promesa = await dueno.PostAsJsonAsync($"/api/v1/cartera/creditos/{conPromesa}/gestiones",
            new { canal = "llamada", resultado = "promesa_pago", fechaPromesaPago = HoyBogota, valorPromesa = 30_000m }, Ct);
        Assert.Equal(HttpStatusCode.OK, promesa.StatusCode);
        var alDia = await CreditoAsync(dueno, "AG-3", 40_000m, "3005553333");

        // RF-CAR-10: primero la promesa de hoy, luego la mora; el crédito al día no aparece.
        // El que más mora tiene va antes, y cada página trae el total de todos.
        var masVencido = await CreditoAsync(dueno, "AG-4", 90_000m, "3005554444");
        await FijarVencimientosAsync(masVencido, HoyBogota.AddDays(-20));
        var pagina = (await dueno.GetFromJsonAsync<PaginaDto<AgendaPruebaDto>>("/api/v1/cartera/agenda", Ct))!;
        Assert.Equal([conPromesa, masVencido, vencido], pagina.Items.Select(a => a.CreditoId));
        Assert.Equal(3, pagina.Total);
        var segunda = (await dueno.GetFromJsonAsync<PaginaDto<AgendaPruebaDto>>("/api/v1/cartera/agenda?tamano=2&pagina=2", Ct))!;
        Assert.Equal((3, vencido), (segunda.Total, Assert.Single(segunda.Items).CreditoId));
        var fuera = (await dueno.GetFromJsonAsync<PaginaDto<AgendaPruebaDto>>("/api/v1/cartera/agenda?tamano=2&pagina=9", Ct))!;
        Assert.Equal((3, 0), (fuera.Total, fuera.Items.Count));

        var agenda = pagina.Items.Where(a => a.CreditoId != masVencido).ToList();
        Assert.Equal(("promesa_hoy", (decimal?)30_000m, "llamada"), (agenda[0].Motivo, agenda[0].ValorPromesa, agenda[0].UltimaGestionCanal));
        Assert.Equal(("cuota_vencida", 10, 40_000m), (agenda[1].Motivo, agenda[1].DiasMora, agenda[1].ValorVencido));
        Assert.DoesNotContain(agenda, a => a.CreditoId == alDia);

        // RF-CAR-08: comprobante para copiar o enviar por WhatsApp desde el celular.
        await AbonarAsync(dueno, vencido, 15_000m);
        var detalle = await dueno.GetFromJsonAsync<JsonElement>($"/api/v1/cartera/creditos/{vencido}", Ct);
        var abonoId = detalle.GetProperty("abonos")[0].GetProperty("id").GetGuid();
        var comprobante = await dueno.GetFromJsonAsync<ComprobantePruebaDto>($"/api/v1/cartera/abonos/{abonoId}/comprobante", Ct);
        Assert.StartsWith("A-", comprobante!.Numero, StringComparison.Ordinal);
        Assert.Equal(65_000m, comprobante.SaldoDespues);
        Assert.Contains("Valor abonado: $15.000 (efectivo)", comprobante.Texto, StringComparison.Ordinal);
        Assert.Contains("Saldo pendiente: $65.000", comprobante.Texto, StringComparison.Ordinal);
        Assert.StartsWith("https://wa.me/573005551111?text=", comprobante.EnlaceWhatsapp, StringComparison.Ordinal);
    }

    // ---------- Ayudas ----------

    private async Task<HttpClient> ClienteAsync(string email, string password) =>
        fixture.CrearCliente((await fixture.LoginAsync(email, password, Ct)).AccessToken);

    private static async Task PoliticaAsync(HttpClient dueno, string recargoTipo, decimal recargoValor, string periodicidad, int diasGracia)
    {
        var politica = await dueno.PutAsJsonAsync("/api/v1/cartera/politica", new
        {
            requiereAprobacionPrimerCredito = false, bloquearSiMora = false, horasValidezSolicitud = 24,
            tipoInteres = "ninguno", tasaInteresMensualPct = 0m, recargoMoraTipo = recargoTipo, recargoMoraValor = recargoValor,
            recargoMoraPeriodicidad = periodicidad, diasGracia,
            recordatorioWhatsappActivo = false, diasRecordatorioPrevio = 2, recordarDiaVencimiento = true, recordarMoraCadaDias = 7,
        }, Ct);
        Assert.True(politica.StatusCode == HttpStatusCode.OK, await politica.Content.ReadAsStringAsync(Ct));
        (await dueno.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();
    }

    /// <summary>Venta a crédito en 2 cuotas mensuales de un producto nuevo; devuelve el id del crédito.</summary>
    private static async Task<Guid> CreditoAsync(HttpClient dueno, string referencia, decimal precio, string telefono)
    {
        var producto = await CatalogoTests.CrearProductoAsync(dueno, new { referencia, nombre = $"Producto {referencia}", precioVenta = precio, costo = precio / 2 });
        (await dueno.PostAsJsonAsync("/api/v1/inventario/ajustes", new { productoId = producto.Id, cantidadFinal = 5m, motivo = "Conteo" }, Ct))
            .EnsureSuccessStatusCode();
        var response = await dueno.PostAsJsonAsync("/api/v1/ventas", new
        {
            tipo = "credito",
            cliente = new
            {
                tipoDocumento = "cc", numeroDocumento = Random.Shared.NextInt64(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture),
                nombre = $"Cliente {referencia}", telefono, autorizaDatos = true,
            },
            lineas = new[] { new { productoId = producto.Id, cantidad = 1m } },
            pagos = Array.Empty<object>(),
            credito = new { numeroCuotas = 2, frecuencia = "mensual", fechaPrimerVencimiento = HoyBogota.AddDays(30) },
        }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var venta = (await response.Content.ReadFromJsonAsync<VentaDto>(Ct))!;
        var creditos = await dueno.GetFromJsonAsync<JsonElement>("/api/v1/cartera/creditos", Ct);
        var lista = creditos.ValueKind == JsonValueKind.Array ? creditos : creditos.GetProperty("items");
        return lista.EnumerateArray().Single(c => c.GetProperty("ventaId").GetGuid() == venta.Id).GetProperty("id").GetGuid();
    }

    /// <summary>D-40: el aviso viejo de un crédito abierto se conserva, porque es lo que evita avisar dos veces lo mismo.</summary>
    [Fact]
    public async Task AvisoDeCreditoVencido_NoSeRepiteAlBorrarLosAvisosViejos()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        await PoliticaAsync(dueno, recargoTipo: "ninguno", recargoValor: 0m, periodicidad: "mensual", diasGracia: 0);
        var credito = await CreditoAsync(dueno, "RET-1", 100_000m, "3001234567");
        await FijarVencimientosAsync(credito, HoyBogota.AddDays(-10));
        var planificador = fixture.Servicios.GetRequiredService<PlanificadorTareas>();
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, HoyBogota, Ct);
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync(Ct);
        await using (var envejecer = new NpgsqlCommand("UPDATE notificaciones SET creado_en = now() - interval '7 months' WHERE entidad_id = @c", conn))
        {
            envejecer.Parameters.AddWithValue("c", credito);
            Assert.Equal(1, await envejecer.ExecuteNonQueryAsync(Ct));
        }

        await planificador.EjecutarMantenimientoAsync(Ct);
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, HoyBogota, Ct);
        Assert.Equal((1, 1), await AvisosAsync());

        // Pagado el crédito ya no se vuelve a avisar: el aviso viejo se puede borrar.
        await AbonarAsync(dueno, credito, 100_000m);
        await planificador.EjecutarMantenimientoAsync(Ct);
        Assert.Equal((0, 0), await AvisosAsync());

        async Task<(int Todos, int Viejos)> AvisosAsync()
        {
            await using var cmd = new NpgsqlCommand(
                "SELECT count(*)::int, (count(*) FILTER (WHERE creado_en < now() - interval '6 months'))::int FROM notificaciones WHERE entidad_id = @c", conn);
            cmd.Parameters.AddWithValue("c", credito);
            await using var lector = await cmd.ExecuteReaderAsync(Ct);
            await lector.ReadAsync(Ct);
            return (lector.GetInt32(0), lector.GetInt32(1));
        }
    }

    private async Task FijarVencimientosAsync(Guid creditoId, DateOnly primera)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand("UPDATE credito_cuotas SET fecha_vencimiento = @f + (numero - 1) * 30 WHERE credito_id = @c", conn);
        cmd.Parameters.AddWithValue("f", primera);
        cmd.Parameters.AddWithValue("c", creditoId);
        await cmd.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<List<CargoPruebaDto>> CargosAsync(HttpClient client, Guid creditoId) =>
        (await client.SeccionAsync<List<CargoPruebaDto>>($"/api/v1/cartera/creditos/{creditoId}", "cargos", Ct))!;

    private static async Task<decimal> SaldoAsync(HttpClient client, Guid creditoId) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/v1/cartera/creditos/{creditoId}", Ct)).GetProperty("saldo").GetDecimal();

    private static async Task AbonarAsync(HttpClient client, Guid creditoId, decimal valor)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/cartera/creditos/{creditoId}/abonos", new { valor, metodoPago = "efectivo" }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        var cuerpo = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == estado, $"{response.StatusCode}: {cuerpo}");
        Assert.Equal(codigo, JsonDocument.Parse(cuerpo).RootElement.GetProperty("code").GetString());
    }
}

// DTOs de prueba: solo las propiedades que las pruebas leen.

public sealed record CargoPruebaDto(Guid Id, int? CuotaNumero, string Tipo, decimal Valor, DateOnly Fecha, string Estado, string? Motivo);

public sealed record AgendaPruebaDto(
    Guid CreditoId, string Motivo, int DiasMora, decimal ValorVencido, decimal? ValorPromesa, string? UltimaGestionCanal);

public sealed record ComprobantePruebaDto(string Numero, decimal Valor, decimal? SaldoDespues, string Texto, string? EnlaceWhatsapp);
