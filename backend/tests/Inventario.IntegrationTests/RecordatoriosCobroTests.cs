using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Inventario.Notificaciones.Infrastructure;
using Inventario.SharedKernel.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>RF-PLT-16, RF-CAR-27 a 31, RN-11 y RN-22: festivos, recordatorios de pago al cliente y webhooks de Twilio.</summary>
public sealed class RecordatoriosCobroTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly TimeSpan Bogota = TimeSpan.FromHours(-5);

    private static DateOnly HoyBogota => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(Bogota).DateTime);

    [Fact]
    public void FestivosDeColombia_LeyEmilianiYPascua()
    {
        Assert.Equal(new DateOnly(2026, 4, 5), FestivosColombia.DomingoDePascua(2026));
        Assert.Equal(new DateOnly(2027, 3, 28), FestivosColombia.DomingoDePascua(2027));

        var festivos = FestivosColombia.Del(2026).Select(f => f.Fecha).ToList();
        Assert.Equal(18, festivos.Count);
        Assert.Contains(new DateOnly(2026, 1, 12), festivos);  // Reyes: 6 de enero (martes) pasa al lunes
        Assert.Contains(new DateOnly(2026, 4, 2), festivos);   // Jueves Santo
        Assert.Contains(new DateOnly(2026, 5, 18), festivos);  // Ascensión
        Assert.Contains(new DateOnly(2026, 6, 8), festivos);   // Corpus Christi
        Assert.Contains(new DateOnly(2026, 6, 15), festivos);  // Sagrado Corazón
        Assert.Contains(new DateOnly(2026, 7, 20), festivos);  // fijo aunque sea lunes o no
        Assert.DoesNotContain(new DateOnly(2026, 1, 6), festivos);

        // RN-11: L–V 7:00 a 19:00 y sábados 8:00 a 15:00; nunca domingos ni festivos.
        Assert.True(HorarioCobro.Permitido(new DateTime(2026, 12, 16, 7, 0, 0), false));
        Assert.False(HorarioCobro.Permitido(new DateTime(2026, 12, 16, 6, 59, 0), false));
        Assert.False(HorarioCobro.Permitido(new DateTime(2026, 12, 16, 19, 0, 0), false));
        Assert.True(HorarioCobro.Permitido(new DateTime(2026, 12, 19, 14, 59, 0), false));
        Assert.False(HorarioCobro.Permitido(new DateTime(2026, 12, 19, 15, 0, 0), false));
        Assert.False(HorarioCobro.Permitido(new DateTime(2026, 12, 20, 10, 0, 0), false));
        Assert.False(HorarioCobro.Permitido(new DateTime(2026, 12, 16, 10, 0, 0), true));

        Assert.Equal("+573001234567", Telefonos.E164("300 123 4567"));
        Assert.Equal("+573001234567", Telefonos.E164("whatsapp:+573001234567"));
        Assert.Null(Telefonos.E164("6012345678"));
    }

    [Fact]
    public async Task Festivos_ElSuperAdminLosCargaOUsaLosCalculados()
    {
        var sa = await fixture.LoginAsync(ApiFixture.SuperAdminEmail, ApiFixture.SuperAdminPassword, Ct);
        using var admin = fixture.CrearCliente(sa.AccessToken);

        var calculados = await admin.GetFromJsonAsync<FestivosPruebaDto>("/api/v1/admin/festivos/2031", Ct);
        Assert.Equal((false, 18), (calculados!.Cargados, calculados.Festivos.Count));

        var cargados = await admin.PutAsJsonAsync("/api/v1/admin/festivos/2031", new { }, Ct);
        Assert.Equal(HttpStatusCode.OK, cargados.StatusCode);
        Assert.True((await admin.GetFromJsonAsync<FestivosPruebaDto>("/api/v1/admin/festivos/2031", Ct))!.Cargados);

        // Corrección: la lista reemplaza la del año.
        var propios = await admin.PutAsJsonAsync("/api/v1/admin/festivos/2031", new
        {
            festivos = new[] { new { fecha = "2031-01-01", nombre = "Año Nuevo" }, new { fecha = "2031-12-25", nombre = "Navidad" } },
        }, Ct);
        Assert.Equal(2, (await propios.Content.ReadFromJsonAsync<FestivosPruebaDto>(Ct))!.Festivos.Count);
        var otroAnio = await admin.PutAsJsonAsync("/api/v1/admin/festivos/2031", new
        {
            festivos = new[] { new { fecha = "2032-01-01", nombre = "Año Nuevo" } },
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, otroAnio.StatusCode);

        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = fixture.CrearCliente((await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct)).AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await dueno.GetAsync("/api/v1/admin/festivos/2031", Ct)).StatusCode);
    }

    [Fact]
    public async Task Recordatorios_AntesElDiaYEnMora_RespetanLaLey2300YLaBaja()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = fixture.CrearCliente((await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct)).AccessToken);
        var politica = await dueno.PutAsJsonAsync("/api/v1/cartera/politica", new
        {
            requiereAprobacionPrimerCredito = false, bloquearSiMora = false, horasValidezSolicitud = 24,
            tipoInteres = "ninguno", tasaInteresMensualPct = 0m, recargoMoraTipo = "ninguno", recargoMoraValor = 0m,
            recargoMoraPeriodicidad = "unico", diasGracia = 0,
            recordatorioWhatsappActivo = true, diasRecordatorioPrevio = 2, recordarDiaVencimiento = true, recordarMoraCadaDias = 7,
        }, Ct);
        Assert.True(politica.StatusCode == HttpStatusCode.OK, await politica.Content.ReadAsStringAsync(Ct));

        var producto = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "C-1", nombre = "Kit de embrague", precioVenta = 300_000m, costo = 200_000m });
        (await dueno.PostAsJsonAsync("/api/v1/inventario/ajustes", new { productoId = producto.Id, cantidadFinal = 5m, motivo = "Conteo" }, Ct))
            .EnsureSuccessStatusCode();
        (await dueno.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();

        var numero = $"3{Random.Shared.NextInt64(100_000_000, 999_999_999)}";
        var whatsapp = "+57" + numero;
        var otroNumero = $"3{Random.Shared.NextInt64(100_000_000, 999_999_999)}";
        var conPermiso = await CreditoAsync(dueno, producto.Id, "Ana Pérez", numero, autoriza: true);
        var sinPermiso = await CreditoAsync(dueno, producto.Id, "Luis Gómez", otroNumero, autoriza: false);

        // Lunes hábil; la cuota vence el miércoles. Los días que se usan no son festivos.
        var lunes = LunesHabil();
        var vence = lunes.AddDays(2);
        await FijarVencimientosAsync(conPermiso, vence);
        await FijarVencimientosAsync(sinPermiso, vence);
        var planificador = fixture.Servicios.GetRequiredService<PlanificadorTareas>();

        // Antes de las 7 a. m. no sale nada (la tarea espera la franja).
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, lunes, Ct, A(lunes, 6));
        Assert.Empty(await RecordatoriosAsync(dueno, conPermiso));

        // RF-CAR-27: dos días antes, una sola vez aunque la tarea corra varias veces.
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, lunes, Ct, A(lunes, 10));
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, lunes, Ct, A(lunes, 11));
        var preventivo = Assert.Single(await RecordatoriosAsync(dueno, conPermiso));
        Assert.Equal(("preventivo", "enviado", whatsapp), (preventivo.Tipo, preventivo.Estado, preventivo.Destino));
        var mensaje = Assert.Single(fixture.Enviadores.A(whatsapp)).Mensaje;
        Assert.Equal("RECORDATORIO_PAGO_CLIENTE", mensaje.Evento);
        Assert.StartsWith("Repuestos", mensaje.Titulo, StringComparison.Ordinal);
        Assert.Contains("vence el", mensaje.Mensaje, StringComparison.Ordinal);
        Assert.Contains("Saldo del crédito: $300.000", mensaje.Mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain("http", mensaje.Mensaje, StringComparison.OrdinalIgnoreCase);

        // RF-CAR-30: queda una gestión automática. RF-CAR-29: sin autorización se omite con el motivo.
        var credito = await dueno.GetFromJsonAsync<JsonElement>($"/api/v1/cartera/creditos/{conPermiso}", Ct);
        var gestion = Assert.Single(credito.GetProperty("gestiones").EnumerateArray());
        Assert.Equal(("whatsapp", true), (gestion.GetProperty("canal").GetString(), gestion.GetProperty("automatica").GetBoolean()));
        var omitido = Assert.Single(await RecordatoriosAsync(dueno, sinPermiso));
        Assert.Equal(("omitido", "sin_autorizacion"), (omitido.Estado, omitido.MotivoOmision));
        Assert.Empty(fixture.Enviadores.A("+57" + otroNumero));

        // Webhook de estado: entregado y luego leído; sin firma válida se rechaza.
        Assert.Equal(HttpStatusCode.NoContent, (await WebhookAsync("estado", new() { ["MessageSid"] = preventivo.ProveedorMensajeId!, ["MessageStatus"] = "delivered" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await WebhookAsync("estado", new() { ["MessageSid"] = preventivo.ProveedorMensajeId!, ["MessageStatus"] = "read" })).StatusCode);
        Assert.Equal("leido", Assert.Single(await RecordatoriosAsync(dueno, conPermiso)).Estado);
        var falso = await WebhookAsync("estado", new() { ["MessageSid"] = preventivo.ProveedorMensajeId!, ["MessageStatus"] = "failed" }, firmaValida: false);
        Assert.Equal(HttpStatusCode.Forbidden, falso.StatusCode);
        Assert.Equal("leido", Assert.Single(await RecordatoriosAsync(dueno, conPermiso)).Estado);

        // El día del vencimiento sale otro.
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, vence, Ct, A(vence, 9));
        Assert.Equal(2, fixture.Enviadores.A(whatsapp).Count);
        Assert.Contains("vence hoy", fixture.Enviadores.A(whatsapp)[1].Mensaje.Mensaje, StringComparison.Ordinal);

        // En mora: ya hubo contacto por WhatsApp esta semana (Ley 2300), así que espera a que pase.
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, vence.AddDays(1), Ct, A(vence.AddDays(1), 10));
        Assert.Equal(2, fixture.Enviadores.A(whatsapp).Count);
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, vence.AddDays(7), Ct, A(vence.AddDays(7), 10));
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, vence.AddDays(7), Ct, A(vence.AddDays(7), 12));
        Assert.Equal(3, fixture.Enviadores.A(whatsapp).Count);
        Assert.Contains("venció el", fixture.Enviadores.A(whatsapp)[2].Mensaje.Mensaje, StringComparison.Ordinal);

        // RF-CAR-31: el cliente responde "Baja." y no recibe más recordatorios.
        var baja = await WebhookAsync("entrante", new() { ["From"] = "whatsapp:" + whatsapp, ["Body"] = " Baja. " });
        Assert.Contains("No te enviaremos más", await baja.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, vence.AddDays(14), Ct, A(vence.AddDays(14), 10));
        Assert.Equal(3, fixture.Enviadores.A(whatsapp).Count);
        var ultimo = (await RecordatoriosAsync(dueno, conPermiso))[0];
        Assert.Equal(("mora", "omitido", "sin_autorizacion"), (ultimo.Tipo, ultimo.Estado, ultimo.MotivoOmision));
    }

    [Fact]
    public async Task Recordatorio_QueCaeEnDomingo_SeOmiteYNoSaleSinActivarlo()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = fixture.CrearCliente((await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct)).AccessToken);
        var producto = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "D-1", nombre = "Batería", precioVenta = 400_000m, costo = 250_000m });
        (await dueno.PostAsJsonAsync("/api/v1/inventario/ajustes", new { productoId = producto.Id, cantidadFinal = 5m, motivo = "Conteo" }, Ct))
            .EnsureSuccessStatusCode();
        (await dueno.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();
        await PoliticaSinAprobacionAsync(dueno, recordatorios: false);
        var numero = $"3{Random.Shared.NextInt64(100_000_000, 999_999_999)}";
        var credito = await CreditoAsync(dueno, producto.Id, "Marta Ruiz", numero, autoriza: true);

        var domingo = HoyBogota.AddDays(3);
        while (domingo.DayOfWeek != DayOfWeek.Sunday) domingo = domingo.AddDays(1);
        await FijarVencimientosAsync(credito, domingo.AddDays(2));
        var planificador = fixture.Servicios.GetRequiredService<PlanificadorTareas>();

        // Sin activarlos en la política, no hay recordatorios.
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, domingo, Ct, A(domingo, 10));
        Assert.Empty(await RecordatoriosAsync(dueno, credito));

        await PoliticaSinAprobacionAsync(dueno, recordatorios: true);
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, domingo, Ct, A(domingo, 10));
        var omitido = Assert.Single(await RecordatoriosAsync(dueno, credito));
        Assert.Equal(("preventivo", "omitido", "fuera_horario"), (omitido.Tipo, omitido.Estado, omitido.MotivoOmision));
        Assert.Empty(fixture.Enviadores.A("+57" + numero));
    }

    [Fact]
    public async Task GestionManual_AdvierteLey2300SinBloquear()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = fixture.CrearCliente((await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct)).AccessToken);
        var producto = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "G-1", nombre = "Llanta", precioVenta = 200_000m, costo = 120_000m });
        (await dueno.PostAsJsonAsync("/api/v1/inventario/ajustes", new { productoId = producto.Id, cantidadFinal = 5m, motivo = "Conteo" }, Ct))
            .EnsureSuccessStatusCode();
        (await dueno.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();
        await PoliticaSinAprobacionAsync(dueno, recordatorios: false);
        var credito = await CreditoAsync(dueno, producto.Id, "Pedro Díaz", $"3{Random.Shared.NextInt64(100_000_000, 999_999_999)}", autoriza: false);

        async Task<List<string>> GestionAsync(string canal)
        {
            var respuesta = await dueno.PostAsJsonAsync($"/api/v1/cartera/creditos/{credito}/gestiones", new { canal, resultado = "contactado" }, Ct);
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            var json = await respuesta.Content.ReadFromJsonAsync<JsonElement>(Ct);
            // El aviso de horario depende de la hora en que corre la prueba.
            return [.. json.GetProperty("advertencias").EnumerateArray().Select(a => a.GetString()!).Where(a => !a.StartsWith("Fuera del horario", StringComparison.Ordinal))];
        }

        Assert.Empty(await GestionAsync("llamada"));
        Assert.Contains(await GestionAsync("llamada"), a => a.Contains("máximo uno por semana por canal", StringComparison.Ordinal));
        Assert.Contains(await GestionAsync("whatsapp"), a => a.Contains("no autorizó WhatsApp", StringComparison.Ordinal));
        var presencial = await dueno.PostAsJsonAsync($"/api/v1/cartera/creditos/{credito}/gestiones", new { canal = "presencial_tienda", resultado = "contactado" }, Ct);
        Assert.Empty((await presencial.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("advertencias").EnumerateArray());
    }

    [Fact]
    public async Task CambiosEnElCalendario_AvisanALosVendedores()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = fixture.CrearCliente((await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct)).AccessToken);
        var vendedorEmail = await fixture.CrearVendedorAsync(empresa, Ct);
        using var vendedor = fixture.CrearCliente((await fixture.LoginAsync(vendedorEmail, empresa.DuenoPassword, Ct)).AccessToken);

        var categorias = await dueno.GetFromJsonAsync<List<CategoriaGastoCalendarioDto>>("/api/v1/gastos/categorias", Ct);
        var respuesta = await dueno.PostAsJsonAsync("/api/v1/calendario/obligaciones", new
        {
            nombre = "Arriendo del local", categoriaGastoId = categorias!.Single(c => c.Nombre == "Arriendo").Id, montoEstimado = 1_500_000m,
            frecuencia = "mensual", fechaInicio = "2027-01-31",
        }, Ct);
        var obligacion = (await respuesta.Content.ReadFromJsonAsync<ObligacionCalendarioDto>(Ct))!;
        var ajuste = await dueno.PutAsJsonAsync($"/api/v1/calendario/obligaciones/{obligacion.Id}/ocurrencias/2027-03-31",
            new { monto = 1_600_000m, fechaVencimiento = "2027-04-02" }, Ct);
        Assert.Equal(HttpStatusCode.OK, ajuste.StatusCode);

        var avisos = (await vendedor.GetFromJsonAsync<PaginaDto<NotificacionPruebaDto>>("/api/v1/notificaciones", Ct))!.Items;
        Assert.Equal(2, avisos.Count(a => a.Evento == "CALENDARIO_MODIFICADO" && a.EntidadId == obligacion.Id));
        Assert.Contains(avisos, a => a.Mensaje.Contains("$1.600.000 y vence el 02/04/2027", StringComparison.Ordinal));
        Assert.Empty((await dueno.GetFromJsonAsync<PaginaDto<NotificacionPruebaDto>>("/api/v1/notificaciones", Ct))!.Items);
    }

    // ---------- Ayudas ----------

    private static DateTimeOffset A(DateOnly dia, int hora) => new(dia.ToDateTime(new TimeOnly(hora, 0)), Bogota);

    /// <summary>Un lunes desde dentro de 3 días cuyo lunes, miércoles, jueves y miércoles de las 2 semanas siguientes no son festivos.</summary>
    private static DateOnly LunesHabil()
    {
        for (var d = HoyBogota.AddDays(3); ; d = d.AddDays(1))
        {
            if (d.DayOfWeek != DayOfWeek.Monday) continue;
            var festivos = FestivosColombia.Del(d.Year).Concat(FestivosColombia.Del(d.Year + 1)).Select(f => f.Fecha).ToHashSet();
            if (new[] { d, d.AddDays(2), d.AddDays(3), d.AddDays(9), d.AddDays(16) }.All(x => !festivos.Contains(x))) return d;
        }
    }

    private static async Task PoliticaSinAprobacionAsync(HttpClient dueno, bool recordatorios)
    {
        var politica = await dueno.PutAsJsonAsync("/api/v1/cartera/politica", new
        {
            requiereAprobacionPrimerCredito = false, bloquearSiMora = false, horasValidezSolicitud = 24,
            tipoInteres = "ninguno", tasaInteresMensualPct = 0m, recargoMoraTipo = "ninguno", recargoMoraValor = 0m,
            recargoMoraPeriodicidad = "unico", diasGracia = 0,
            recordatorioWhatsappActivo = recordatorios, diasRecordatorioPrevio = 2, recordarDiaVencimiento = true, recordarMoraCadaDias = 7,
        }, Ct);
        Assert.True(politica.StatusCode == HttpStatusCode.OK, await politica.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>Venta a crédito de una unidad a un cliente nuevo; devuelve el id del crédito.</summary>
    private static async Task<Guid> CreditoAsync(HttpClient client, Guid productoId, string nombre, string whatsapp, bool autoriza)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ventas", new
        {
            tipo = "credito",
            cliente = new
            {
                tipoDocumento = "cc", numeroDocumento = Random.Shared.NextInt64(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture),
                nombre, telefono = whatsapp, whatsapp, autorizaDatos = true, autorizaWhatsapp = autoriza,
            },
            lineas = new[] { new { productoId, cantidad = 1m } },
            pagos = Array.Empty<object>(),
            credito = new { numeroCuotas = 3, frecuencia = "mensual", fechaPrimerVencimiento = HoyBogota.AddDays(30) },
        }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var venta = (await response.Content.ReadFromJsonAsync<VentaDto>(Ct))!;

        var creditos = await client.GetFromJsonAsync<JsonElement>("/api/v1/cartera/creditos", Ct);
        var lista = creditos.ValueKind == JsonValueKind.Array ? creditos : creditos.GetProperty("items");
        return lista.EnumerateArray().Single(c => c.GetProperty("ventaId").GetGuid() == venta.Id).GetProperty("id").GetGuid();
    }

    /// <summary>La primera cuota vence ese día y las demás cada 30 días.</summary>
    private async Task FijarVencimientosAsync(Guid creditoId, DateOnly primera)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand(
            "UPDATE credito_cuotas SET fecha_vencimiento = @f + (numero - 1) * 30 WHERE credito_id = @c", conn);
        cmd.Parameters.AddWithValue("f", primera);
        cmd.Parameters.AddWithValue("c", creditoId);
        Assert.Equal(3, await cmd.ExecuteNonQueryAsync(Ct));
    }

    private static async Task<List<RecordatorioPruebaDto>> RecordatoriosAsync(HttpClient client, Guid creditoId) =>
        (await client.GetFromJsonAsync<List<RecordatorioPruebaDto>>($"/api/v1/cartera/creditos/{creditoId}/recordatorios", Ct))!;

    /// <summary>Petición como la de Twilio, firmada con el Auth Token (algoritmo documentado por Twilio).</summary>
    private async Task<HttpResponseMessage> WebhookAsync(string ruta, Dictionary<string, string> campos, bool firmaValida = true)
    {
        var url = $"{ApiFixture.TwilioUrlPublica}/api/v1/webhooks/twilio/{ruta}";
        var datos = new StringBuilder(url);
        foreach (var (nombre, valor) in campos.OrderBy(c => c.Key, StringComparer.Ordinal)) datos.Append(nombre).Append(valor);
#pragma warning disable CA5350 // Así firma Twilio.
        var firma = Convert.ToBase64String(HMACSHA1.HashData(
            Encoding.UTF8.GetBytes(firmaValida ? ApiFixture.TwilioAuthToken : "otro-token"), Encoding.UTF8.GetBytes(datos.ToString())));
#pragma warning restore CA5350

        using var client = fixture.CrearCliente();
        using var solicitud = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/webhooks/twilio/{ruta}") { Content = new FormUrlEncodedContent(campos) };
        solicitud.Headers.Add("X-Twilio-Signature", firma);
        return await client.SendAsync(solicitud, Ct);
    }
}

// DTOs de prueba: solo las propiedades que las pruebas leen.

public sealed record FestivoPruebaDto(DateOnly Fecha, string Nombre);

public sealed record FestivosPruebaDto(int Anio, bool Cargados, List<FestivoPruebaDto> Festivos);

public sealed record RecordatorioPruebaDto(
    Guid Id, string Tipo, DateOnly Fecha, string? Destino, string Estado, string? MotivoOmision, string? ProveedorMensajeId, Guid? GestionCobroId);
