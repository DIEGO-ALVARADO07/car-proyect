using System.Net;
using System.Net.Http.Json;
using Inventario.Notificaciones.Application;
using Inventario.Notificaciones.Infrastructure;
using Inventario.Notificaciones.Infrastructure.Envios;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>RF-NOT-01 a 07, RF-CAJ-04, RF-CAT-08 y RF-CAL-05: avisos, canales, reglas, preferencias y tope de WhatsApp.</summary>
public sealed class NotificacionesTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly TimeZoneInfo Bogota = TimeZoneInfo.FindSystemTimeZoneById("America/Bogota");

    private static DateOnly HoyBogota => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Bogota).DateTime);

    [Fact]
    public async Task VentaDelVendedor_LlegaAlDuenoEnLaCampanitaYPorPush()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa);
        var vendedorEmail = await fixture.CrearVendedorAsync(empresa, Ct);
        using var vendedor = await ClienteAsync(vendedorEmail, empresa);
        var token = $"tok-{Guid.NewGuid():N}";
        await RegistrarDispositivoAsync(dueno, token);

        var producto = await ProductoConStockAsync(dueno, "N-1", 25_000m, 10);
        await AbrirCajaAsync(vendedor, 0m);
        var venta = await VenderAsync(vendedor, producto, 25_000m);

        // RF-NOT-01: la campanita del Dueño enlaza la venta; el vendedor que vendió no se avisa.
        var aviso = Assert.Single(await NotificacionesAsync(dueno));
        Assert.Equal(("VENTA_REGISTRADA", "venta", (Guid?)venta), (aviso.Evento, aviso.EntidadTipo, aviso.EntidadId));
        Assert.Contains("$25.000", aviso.Mensaje, StringComparison.Ordinal);
        Assert.Empty(await NotificacionesAsync(vendedor));
        Assert.Equal(1, await NoLeidasAsync(dueno));

        // RF-NOT-02: el push sale por el dispositivo registrado. La regla no tiene WhatsApp para ventas.
        await DespacharTodoAsync();
        var push = Assert.Single(fixture.Enviadores.A(token));
        Assert.Equal(("push", "VENTA_REGISTRADA", venta.ToString()), (push.Canal, push.Mensaje.Evento, push.Mensaje.Datos["entidadId"]));
        var envios = await dueno.GetFromJsonAsync<PaginaDto<EnvioNotificacionDto>>("/api/v1/notificaciones/envios", Ct);
        Assert.Equal(("push", "enviado"), (Assert.Single(envios!.Items).Canal, envios.Items[0].Estado));

        var leida = await dueno.PostAsync($"/api/v1/notificaciones/{aviso.Id}/leida", null, Ct);
        Assert.Equal(HttpStatusCode.OK, leida.StatusCode);
        Assert.Equal(0, await NoLeidasAsync(dueno));

        // Al cerrar sesión el dispositivo se da de baja: ya no recibe push.
        (await dueno.PostAsJsonAsync("/api/v1/notificaciones/dispositivos/baja", new { token }, Ct)).EnsureSuccessStatusCode();
        await VenderAsync(vendedor, producto, 25_000m);
        await DespacharTodoAsync();
        Assert.Single(fixture.Enviadores.A(token));
        Assert.Equal(1, await NoLeidasAsync(dueno));
    }

    [Fact]
    public async Task PushEnNavegador_LaApiEntregaLaConfiguracionWebSoloConSesion()
    {
        using var anonimo = fixture.CrearCliente();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.GetAsync("/api/v1/notificaciones/push/configuracion", Ct)).StatusCode);

        var empresa = await fixture.CrearEmpresaAsync("Push web", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa);
        var config = await dueno.GetFromJsonAsync<ConfiguracionPushWeb>("/api/v1/notificaciones/push/configuracion", Ct);
        Assert.NotNull(config);
        Assert.True(config.Activo);
        Assert.Equal(("prueba", "123456", "1:123456:web:abc", "vapid-prueba"), (config.ProjectId, config.MessagingSenderId, config.AppId, config.VapidKey));

        // Sin la cuenta de servicio, o con la configuración web incompleta, la web no ofrece el push.
        var web = new OpcionesFirebaseWeb { ApiKey = "a", ProjectId = "p", MessagingSenderId = "1", AppId = "x", VapidKey = "v" };
        Assert.True(ConfiguracionPushWeb.Desde(web, envioConfigurado: true).Activo);
        Assert.False(ConfiguracionPushWeb.Desde(web, envioConfigurado: false).Activo);
        Assert.False(ConfiguracionPushWeb.Desde(new OpcionesFirebaseWeb { ApiKey = "a", ProjectId = "p", MessagingSenderId = "1", AppId = "x" }, true).Activo);
        Assert.Null(ConfiguracionPushWeb.Desde(null, true).VapidKey);
    }

    [Fact]
    public async Task CierreConDiferenciaYCambioDePrecio_AvisanAlDuenoYALosVendedores()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa);
        using var vendedor = await ClienteAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa);

        // RF-CAJ-04: faltante en el arqueo.
        var sesion = await AbrirCajaAsync(vendedor, 100_000m);
        var cierre = await vendedor.PostAsJsonAsync($"/api/v1/caja/sesiones/{sesion}/cerrar",
            new { efectivoContado = 95_000m, justificacion = "Se dio mal un cambio" }, Ct);
        Assert.Equal(HttpStatusCode.OK, cierre.StatusCode);
        var diferencia = Assert.Single(await NotificacionesAsync(dueno));
        Assert.Equal(("CIERRE_CAJA_DIFERENCIA", (Guid?)sesion), (diferencia.Evento, diferencia.EntidadId));
        Assert.Contains("faltante de $5.000", diferencia.Mensaje, StringComparison.Ordinal);

        // Sin diferencia no hay aviso.
        var otra = await AbrirCajaAsync(vendedor, 50_000m);
        (await vendedor.PostAsJsonAsync($"/api/v1/caja/sesiones/{otra}/cerrar", new { efectivoContado = 50_000m }, Ct)).EnsureSuccessStatusCode();
        Assert.Single(await NotificacionesAsync(dueno));

        // RF-CAT-08: cambiar el precio avisa a los vendedores (no al Dueño que lo cambió).
        var producto = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "P-1", nombre = "Pastillas", precioVenta = 80_000m, costo = 50_000m });
        var precio = await CatalogoTests.EditarProductoAsync(dueno, producto.Id,
            new { referencia = "P-1", nombre = "Pastillas", precioVenta = 85_000m, costo = 50_000m });
        Assert.Equal(HttpStatusCode.OK, precio.StatusCode);
        var cambio = Assert.Single(await NotificacionesAsync(vendedor));
        Assert.Equal(("PRODUCTO_MODIFICADO", (Guid?)producto.Id), (cambio.Evento, cambio.EntidadId));
        Assert.Contains("$80.000 → $85.000", cambio.Mensaje, StringComparison.Ordinal);

        // Otro dato (ubicación) no avisa; inactivarlo sí.
        (await CatalogoTests.EditarProductoAsync(dueno, producto.Id,
            new { referencia = "P-1", nombre = "Pastillas", precioVenta = 85_000m, costo = 50_000m, ubicacion = "Estante 2" })).EnsureSuccessStatusCode();
        Assert.Single(await NotificacionesAsync(vendedor));
        (await dueno.PostAsync($"/api/v1/productos/{producto.Id}/inactivar", null, Ct)).EnsureSuccessStatusCode();
        var avisos = await NotificacionesAsync(vendedor);
        Assert.Equal(2, avisos.Count);
        Assert.Contains("estado: inactivo", avisos[0].Mensaje, StringComparison.Ordinal);
        Assert.Single(await NotificacionesAsync(dueno));
    }

    [Fact]
    public async Task ReglasYPreferencias_ElDuenoApagaEventosYCadaUsuarioEligeSusCanales()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa);
        using var vendedor = await ClienteAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa);
        var token = $"tok-{Guid.NewGuid():N}";
        await RegistrarDispositivoAsync(dueno, token);

        // Solo quien tiene el permiso configura las reglas de la empresa.
        var reglas = await dueno.SeccionAsync<List<ReglaNotificacionDto>>("/api/v1/notificaciones/reglas", "reglas", Ct);
        Assert.Equal(16, reglas!.Count);
        Assert.False(reglas.Single(r => r.Evento == "VENTA_REGISTRADA").AdmiteWhatsapp);
        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.GetAsync("/api/v1/notificaciones/reglas", Ct)).StatusCode);

        // RF-NOT-05: el evento apagado no avisa.
        var apagar = await dueno.PutAsJsonAsync("/api/v1/notificaciones/reglas", new[]
        {
            new { evento = "VENTA_REGISTRADA", activa = false, canalInapp = true, canalPush = true, canalWhatsapp = false },
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, apagar.StatusCode);
        var producto = await ProductoConStockAsync(dueno, "R-1", 10_000m, 10);
        await AbrirCajaAsync(vendedor, 0m);
        await VenderAsync(vendedor, producto, 10_000m);
        Assert.Empty(await NotificacionesAsync(dueno));

        // RF-NOT-04: el Dueño no quiere push de ventas: le queda solo la campanita.
        await dueno.PutAsJsonAsync("/api/v1/notificaciones/reglas", new[]
        {
            new { evento = "VENTA_REGISTRADA", activa = true, canalInapp = true, canalPush = true, canalWhatsapp = false },
        }, Ct);
        var preferencias = await dueno.PutAsJsonAsync("/api/v1/notificaciones/preferencias", new
        {
            eventos = new[] { new { evento = "VENTA_REGISTRADA", recibirPush = false, recibirWhatsapp = false } },
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, preferencias.StatusCode);
        await VenderAsync(vendedor, producto, 10_000m);
        await DespacharTodoAsync();
        Assert.Single(await NotificacionesAsync(dueno));
        Assert.Empty(fixture.Enviadores.A(token));

        // Horario de silencio que cubre la hora actual: el push queda programado para después.
        var ahora = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Bogota).DateTime);
        await dueno.PutAsJsonAsync("/api/v1/notificaciones/preferencias", new
        {
            eventos = new[] { new { evento = "VENTA_REGISTRADA", recibirPush = true, recibirWhatsapp = false } },
            silencio = new { desde = ahora.AddHours(-1).ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), hasta = ahora.AddHours(1).ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) },
        }, Ct);
        await VenderAsync(vendedor, producto, 10_000m);
        await DespacharTodoAsync();
        Assert.Equal(2, (await NotificacionesAsync(dueno)).Count);
        Assert.Empty(fixture.Enviadores.A(token));
        var pendientes = await dueno.GetFromJsonAsync<PaginaDto<EnvioNotificacionDto>>("/api/v1/notificaciones/envios?estado=pendiente", Ct);
        Assert.Single(pendientes!.Items);
    }

    [Fact]
    public async Task PagosDelNegocio_AvisanUnaSolaVezPorCampanitaYWhatsAppHastaElTopeDelPlan()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa);
        var telefono = $"3{Random.Shared.NextInt64(100_000_000, 999_999_999)}";
        await DefinirTelefonoAsync(empresa.DuenoEmail, telefono);

        // Al Dueño le falta un mensaje para el tope del plan este mes.
        var tope = await TopeWhatsappAsync(empresa.TenantId);
        await UsoWhatsappAsync(empresa.TenantId, tope - 1);

        var categorias = await dueno.GetFromJsonAsync<List<CategoriaGastoCalendarioDto>>("/api/v1/gastos/categorias", Ct);
        var arriendo = categorias!.Single(c => c.Nombre == "Arriendo").Id;
        foreach (var (nombre, dias) in new[] { ("Arriendo del local", 2), ("Energía", 1) })
        {
            var response = await dueno.PostAsJsonAsync("/api/v1/calendario/obligaciones", new
            {
                nombre, categoriaGastoId = arriendo, montoEstimado = 1_000_000m, fechaInicio = HoyBogota.AddDays(dias), diasAviso = 3,
            }, Ct);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        // RF-CAL-05: la tarea corre varias veces al día, pero cada pago avisa una sola vez.
        var planificador = fixture.Servicios.GetRequiredService<PlanificadorTareas>();
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, HoyBogota, Ct);
        await planificador.EjecutarEmpresaAsync(empresa.TenantId, HoyBogota, Ct);
        var avisos = await NotificacionesAsync(dueno);
        Assert.Equal(2, avisos.Count(a => a.Evento == "PAGO_PROXIMO"));

        // RF-NOT-06: el primer WhatsApp completa el tope; los demás se omiten y el Dueño queda avisado. Los lunes
        // y el primer día del mes sale además el resumen periódico.
        await DespacharTodoAsync();
        Assert.Single(fixture.Enviadores.A(telefono));
        var uso = await dueno.SeccionAsync<UsoWhatsappNotificacionDto>("/api/v1/notificaciones/reglas", "whatsapp", Ct);
        Assert.Equal((tope, (int?)tope), (uso!.MensajesEnviados, uso.Tope));
        var omitidos = await dueno.GetFromJsonAsync<PaginaDto<EnvioNotificacionDto>>("/api/v1/notificaciones/envios?estado=omitido&canal=whatsapp", Ct);
        Assert.Contains(omitidos!.Items, e => e.Evento == "PAGO_PROXIMO");
        Assert.All(omitidos.Items, e => Assert.Contains("tope mensual", e.Error, StringComparison.Ordinal));
        Assert.Single(await NotificacionesAsync(dueno), a => a.Evento == "TOPE_WHATSAPP");
    }

    [Fact]
    public async Task EnvioFallido_SeReintentaMasTarde()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa);
        using var vendedor = await ClienteAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa);
        await RegistrarDispositivoAsync(dueno, $"falla-{Guid.NewGuid():N}");

        var producto = await ProductoConStockAsync(dueno, "F-1", 5_000m, 5);
        await AbrirCajaAsync(vendedor, 0m);
        await VenderAsync(vendedor, producto, 5_000m);
        await DespacharTodoAsync();

        // RF-NOT-07: queda con el error y vuelve a la cola con espera creciente (no se reintenta en seguida).
        var envio = Assert.Single((await dueno.GetFromJsonAsync<PaginaDto<EnvioNotificacionDto>>("/api/v1/notificaciones/envios", Ct))!.Items);
        Assert.Equal(("pendiente", 1, "Error simulado"), (envio.Estado, envio.Intentos, envio.Error));
    }

    // ---------- Ayudas ----------

    private async Task<HttpClient> ClienteAsync(string email, EmpresaPrueba empresa)
    {
        var tokens = await fixture.LoginAsync(email, empresa.DuenoPassword, Ct);
        return fixture.CrearCliente(tokens.AccessToken);
    }

    private static async Task RegistrarDispositivoAsync(HttpClient client, string token)
    {
        var response = await client.PostAsJsonAsync("/api/v1/notificaciones/dispositivos", new { token, plataforma = "android" }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<List<NotificacionPruebaDto>> NotificacionesAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<PaginaDto<NotificacionPruebaDto>>("/api/v1/notificaciones", Ct))!.Items;

    private static async Task<int> NoLeidasAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<ContadorDto>("/api/v1/notificaciones/no-leidas", Ct))!.NoLeidas;

    /// <summary>Lo que haría el servicio en segundo plano: vaciar la cola de envíos listos.</summary>
    private async Task DespacharTodoAsync()
    {
        for (var i = 0; i < 20; i++)
        {
            await using var alcance = fixture.Servicios.CreateAsyncScope();
            var despachados = await alcance.ServiceProvider.GetRequiredService<DespachadorEnvios>().DespacharAsync(200, Ct);
            if (despachados == 0) return;
        }
    }

    private static async Task<Guid> ProductoConStockAsync(HttpClient client, string referencia, decimal precio, decimal stock)
    {
        var producto = await CatalogoTests.CrearProductoAsync(client, new { referencia, nombre = $"Producto {referencia}", precioVenta = precio, costo = precio / 2 });
        var ajuste = await client.PostAsJsonAsync("/api/v1/inventario/ajustes",
            new { productoId = producto.Id, cantidadFinal = stock, motivo = "Conteo inicial" }, Ct);
        Assert.Equal(HttpStatusCode.OK, ajuste.StatusCode);
        return producto.Id;
    }

    private static async Task<Guid> AbrirCajaAsync(HttpClient client, decimal monto)
    {
        var response = await client.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = monto }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SesionCajaDto>(Ct))!.Id;
    }

    private static async Task<Guid> VenderAsync(HttpClient client, Guid productoId, decimal pago)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ventas", new
        {
            lineas = new[] { new { productoId, cantidad = 1m } },
            pagos = new[] { new { metodoPago = "efectivo", valor = pago } },
        }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<VentaDto>(Ct))!.Id;
    }

    private async Task DefinirTelefonoAsync(string email, string telefono)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand("UPDATE usuarios SET telefono = @t WHERE email = @e", conn);
        cmd.Parameters.AddWithValue("t", telefono);
        cmd.Parameters.AddWithValue("e", email);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync(Ct));
    }

    private async Task<int> TopeWhatsappAsync(Guid tenantId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT p.max_whatsapp_mes FROM tenants t JOIN planes p ON p.id = t.plan_id WHERE t.id = @id", conn);
        cmd.Parameters.AddWithValue("id", tenantId);
        return (int)(await cmd.ExecuteScalarAsync(Ct))!;
    }

    private async Task UsoWhatsappAsync(Guid tenantId, int mensajes)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO uso_whatsapp_mensual (id, tenant_id, periodo, mensajes_enviados, costo_usd) VALUES (@id, @t, @p, @m, 0)", conn);
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("p", new DateOnly(HoyBogota.Year, HoyBogota.Month, 1));
        cmd.Parameters.AddWithValue("m", mensajes);
        await cmd.ExecuteNonQueryAsync(Ct);
    }
}

// DTOs de prueba: solo las propiedades que las pruebas leen.

public sealed record NotificacionPruebaDto(Guid Id, string Evento, string Titulo, string Mensaje, string? EntidadTipo, Guid? EntidadId, bool Leida);

public sealed record ReglaNotificacionDto(string Evento, bool Activa, bool CanalWhatsapp, bool AdmiteWhatsapp);

public sealed record EnvioNotificacionDto(Guid Id, string Evento, string Canal, string Estado, int Intentos, string? Error);

public sealed record UsoWhatsappNotificacionDto(DateOnly Periodo, int MensajesEnviados, int? Tope, decimal CostoUsd);
