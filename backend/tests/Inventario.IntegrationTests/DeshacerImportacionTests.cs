using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Inventario.Importacion.Domain;
using Inventario.Notificaciones.Infrastructure;
using Inventario.SharedKernel.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Inventario.IntegrationTests.ImportacionTests;

namespace Inventario.IntegrationTests;

/// <summary>D-44: deshacer una importación guardada (RF-IMP-15), eliminarla (RF-IMP-14) y reactivarla (RF-PLT-18).</summary>
public sealed class DeshacerImportacionTests(ApiFixture fixture)
{
    private static readonly string[] Encabezados = ["Referencia", "Nombre", "Costo", "Precio", "Cantidad"];
    private static readonly int[] FilaVendida = [7];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deshacer_RetiraLoQueNadieUsoYElArchivoSePuedeConfirmarOtraVez()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        var antes = await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "YA-ESTABA", nombre = "Viejo", precioVenta = 5000m });
        var vista = await SubirAsync(dueno, Excel(Encabezados,
            ["LIBRE", "Libre", 1000, 2000, 4],            // fila 2
            ["EDITADO", "Editado a mano", 1000, 2000, 4], // 3
            [null, "Sin referencia", 1000, 2000, 1],      // 4
            ["LIBRE", "Libre repetido", 1000, 2000, 7],   // 5: se crea como LIBRE-2
            ["YA-ESTABA", "Nuevo nombre", null, null, 9], // 6: actualiza el que ya existía
            ["VENDIDO", "Vendido", 1000, 8000, 4],        // 7 en adelante: en uso
            ["SOLICITADO", "En una solicitud", 1000, 2000, 4],
            ["PEDIDO", "En una orden de compra", 1000, 2000, 4],
            ["CONTADO", "En un conteo", 1000, 2000, 4],
            ["AJUSTADO", "Con un ajuste", 1000, 2000, 4],
            ["REIMPORTADO", "En otro archivo", 1000, 2000, 4]), "malo.xlsx");
        await DuplicadosAsync(dueno, vista.Id, "crear_nuevo", 5);
        await DuplicadosAsync(dueno, vista.Id, "actualizar", 6);
        var guardada = await ConfirmarYEsperarAsync(dueno, vista.Id);
        Assert.Equal((10, 1), (guardada.ProductosCreados, guardada.ProductosActualizados));
        await UsarAsync(empresa, dueno);
        var ruta = $"/api/v1/importaciones/{vista.Id}/deshacer";

        var plan = (await dueno.GetFromJsonAsync<PlanDeshacerDto>(ruta, Ct))!;

        Assert.Equal((4, 1, 6, 1), (plan.Retirar, plan.Editados, plan.Conservar, plan.Actualizados));
        Assert.Equal(
            [("AJUSTADO", "movimientos"), ("CONTADO", "conteos"), ("PEDIDO", "compras"), ("REIMPORTADO", "otra_importacion"),
             ("SOLICITADO", "solicitudes"), ("VENDIDO", "ventas")],
            plan.Conservados.Select(c => (c.Referencia, c.Motivo)));

        var deshecha = await LeerAsync<ImportacionDeshechaDto>(await dueno.PostAsync(ruta, null, Ct), HttpStatusCode.OK);

        Assert.Equal((4, 6), (deshecha.Retirados, deshecha.Conservados));
        Assert.Equal(("vista_previa", 0, 0), (deshecha.Importacion.Estado, deshecha.Importacion.ProductosCreados, deshecha.Importacion.FilasProcesadas));
        Assert.Equal((11, 3, 8), (deshecha.Importacion.TotalFilas, deshecha.Importacion.FilasPendientes, deshecha.Importacion.FilasDuplicadas));
        Assert.Equal(["AJUSTADO", "CONTADO", "PEDIDO", "REIMPORTADO", "SOLICITADO", "VENDIDO", "YA-ESTABA"], await ReferenciasAsync(dueno));
        Assert.Equal(3m, (await ProductoAsync(dueno, "VENDIDO")).Stock);
        var actualizado = await ProductoAsync(dueno, "YA-ESTABA");
        Assert.Equal((antes.Id, "Nuevo nombre", 9m), (actualizado.Id, actualizado.Nombre, actualizado.Stock)); // no se puede volver atrás

        // Lo que se conservó no se importa otra vez, ni aunque se decida sobre todas las repetidas; actualizar hay que volver a pedirlo.
        var filas = await FilasAsync(dueno, vista.Id, "");
        Assert.Equal([7, 8, 9, 10, 11, 12], filas.Where(f => f.Procesada).Select(f => f.NumeroFila));
        Assert.Equal("omitir", filas.Single(f => f.NumeroFila == 6).AccionDuplicado);
        await DuplicadosAsync(dueno, vista.Id, "crear_nuevo", null);
        await DuplicadosAsync(dueno, vista.Id, "omitir", 6);
        var enElCatalogo = await dueno.PutAsJsonAsync($"/api/v1/importaciones/{vista.Id}/duplicados", new { accion = "crear_nuevo", filas = FilaVendida }, Ct);
        await AssertProblemaAsync(enElCatalogo, HttpStatusCode.BadRequest, "importacion.accion");
        (await dueno.PostAsync($"/api/v1/importaciones/{vista.Id}/revalidar", null, Ct)).EnsureSuccessStatusCode();
        await AssertProblemaAsync(await dueno.PostAsync(ruta, null, Ct), HttpStatusCode.Conflict, "importacion.estado");
        await AssertProblemaAsync(await dueno.GetAsync(ruta, Ct), HttpStatusCode.Conflict, "importacion.estado");

        var otraVez = await ConfirmarYEsperarAsync(dueno, vista.Id);

        Assert.Equal((10, 0, 1, 0), (otraVez.ProductosCreados, otraVez.ProductosActualizados, otraVez.FilasOmitidas, otraVez.FilasFallidas));
        var referencias = await ReferenciasAsync(dueno);
        Assert.Equal(11, referencias.Count);
        Assert.Single(referencias, r => r.StartsWith("SINREF-", StringComparison.Ordinal));
        Assert.Equal(4m, (await ProductoAsync(dueno, "LIBRE")).Stock);
        Assert.Equal(7m, (await ProductoAsync(dueno, "LIBRE-2")).Stock);
        Assert.Equal(3m, (await ProductoAsync(dueno, "VENDIDO")).Stock);

        // Queda quién lo deshizo.
        var bitacora = await dueno.GetFromJsonAsync<JsonElement>($"/api/v1/auditoria?entidadId={vista.Id}", Ct);
        Assert.Contains("estado_vista_previa", bitacora.GetProperty("items").EnumerateArray().Select(a => a.GetProperty("accion").GetString()));
    }

    [Fact]
    public async Task VenderMientrasSeDeshace_OSeVendeOSeRetiraPeroNuncaLasDos()
    {
        using var dueno = await ClienteDuenoAsync();
        (await dueno.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();
        for (var i = 0; i < 6; i++)
        {
            var vista = await SubirAsync(dueno, Excel(Encabezados, [$"JUNTO-{i}", "Uno", 1000, 8000, 4], [$"APARTE-{i}", "Dos", 1000, 8000, 4]), "j.xlsx");
            await ConfirmarYEsperarAsync(dueno, vista.Id);
            var producto = await ProductoAsync(dueno, $"JUNTO-{i}");

            var vender = VenderAsync(dueno, producto.Id);
            var deshacer = dueno.PostAsync($"/api/v1/importaciones/{vista.Id}/deshacer", null, Ct);
            await Task.WhenAll(vender, deshacer);

            var venta = await vender;
            var resultado = await LeerAsync<ImportacionDeshechaDto>(await deshacer, HttpStatusCode.OK);
            var quedan = (await ReferenciasAsync(dueno)).Where(r => r.EndsWith($"-{i}", StringComparison.Ordinal)).ToList();
            if (venta.StatusCode == HttpStatusCode.Created)
            {
                Assert.Equal((1, 1), (resultado.Retirados, resultado.Conservados));
                Assert.Equal([$"JUNTO-{i}"], quedan);
                Assert.Equal(3m, (await ProductoAsync(dueno, $"JUNTO-{i}")).Stock);
            }
            else
            {
                // Se retiró, o se conservó porque la venta lo tenía tomado y al final no se pudo hacer.
                Assert.True(venta.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict or HttpStatusCode.BadRequest,
                    $"{venta.StatusCode} {await venta.Content.ReadAsStringAsync(Ct)}");
                Assert.Equal(resultado.Conservados, quedan.Count);
            }
        }
    }

    [Fact]
    public async Task Eliminar_OcultaElArchivoSinTocarLosProductosYElSuperAdminLoReactiva()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        using var ajeno = await ClienteDuenoAsync();
        using var superAdmin = await ClienteSuperAdminAsync();
        var vista = await SubirAsync(dueno, Excel(Encabezados, ["ELI-1", "Uno", 1000, 2000, 4]), "eliminar.xlsx");
        await ConfirmarYEsperarAsync(dueno, vista.Id);
        var ruta = $"/api/v1/importaciones/{vista.Id}";

        await AssertProblemaAsync(await ajeno.DeleteAsync(ruta, Ct), HttpStatusCode.NotFound, "importacion.no_encontrada");
        await AssertProblemaAsync(await ajeno.PostAsync($"{ruta}/deshacer", null, Ct), HttpStatusCode.NotFound, "importacion.no_encontrada");
        Assert.Equal(HttpStatusCode.NoContent, (await dueno.DeleteAsync(ruta, Ct)).StatusCode);

        foreach (var oculta in new[] { ruta, $"{ruta}/filas", $"{ruta}/reporte", $"{ruta}/deshacer" })
            await AssertProblemaAsync(await dueno.GetAsync(oculta, Ct), HttpStatusCode.NotFound, "importacion.no_encontrada");
        foreach (var accion in new[] { "confirmar", "cancelar", "revalidar", "deshacer" })
            await AssertProblemaAsync(await dueno.PostAsync($"{ruta}/{accion}", null, Ct), HttpStatusCode.NotFound, "importacion.no_encontrada");
        await AssertProblemaAsync(await dueno.DeleteAsync(ruta, Ct), HttpStatusCode.NotFound, "importacion.no_encontrada");
        Assert.Equal(0, (await dueno.GetFromJsonAsync<PaginaDto<ImportacionDto>>("/api/v1/importaciones", Ct))!.Total);
        Assert.Equal(4m, (await ProductoAsync(dueno, "ELI-1")).Stock);

        const string eliminadas = "/api/v1/admin/importaciones-eliminadas";
        Assert.Equal(HttpStatusCode.Forbidden, (await dueno.GetAsync(eliminadas, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dueno.PostAsync($"{eliminadas}/{vista.Id}/reactivar", null, Ct)).StatusCode);
        var lista = await superAdmin.GetFromJsonAsync<PaginaDto<ImportacionEliminadaDto>>($"{eliminadas}?empresaId={empresa.TenantId}", Ct);
        var eliminada = Assert.Single(lista!.Items);
        Assert.Equal((vista.Id, "eliminar.xlsx", "procesada", 1), (eliminada.Id, eliminada.NombreArchivo, eliminada.Estado, eliminada.ProductosCreados));
        Assert.StartsWith("Repuestos", eliminada.Empresa, StringComparison.Ordinal);
        Assert.Equal("Dueño de Repuestos", eliminada.EliminadaPor);
        Assert.Equal(TimeSpan.FromDays(15), eliminada.SeBorraEn - eliminada.EliminadaEn);

        Assert.Equal(HttpStatusCode.NoContent, (await superAdmin.PostAsync($"{eliminadas}/{vista.Id}/reactivar", null, Ct)).StatusCode);

        var reactivada = (await dueno.GetFromJsonAsync<ImportacionDto>(ruta, Ct))!;
        Assert.Equal(("procesada", 1), (reactivada.Estado, reactivada.ProductosCreados));
        Assert.Equal(1, (await dueno.GetFromJsonAsync<PlanDeshacerDto>($"{ruta}/deshacer", Ct))!.Retirar); // sirve igual que antes
        await AssertProblemaAsync(await superAdmin.PostAsync($"{eliminadas}/{vista.Id}/reactivar", null, Ct), HttpStatusCode.NotFound, "importacion.no_eliminada");

        // El Dueño ve en su bitácora quién lo eliminó y quién lo reactivó.
        var bitacora = await dueno.GetFromJsonAsync<JsonElement>($"/api/v1/auditoria?entidadId={vista.Id}", Ct);
        Assert.Equal(["reactivar", "eliminar", "estado_procesada", "estado_procesando"],
            bitacora.GetProperty("items").EnumerateArray().Select(a => a.GetProperty("accion").GetString()));
    }

    [Fact]
    public async Task EliminadaHaceMasDe15Dias_SeBorraSolaYSusProductosQuedan()
    {
        using var dueno = await ClienteDuenoAsync();
        var ids = new List<Guid>();
        foreach (var dias in new[] { 16, 14, 0 })
        {
            var vista = await SubirAsync(dueno, Excel(Encabezados, [$"DIAS-{dias}", "Producto", 1000, 2000, 4]), $"{dias}.xlsx");
            await ConfirmarYEsperarAsync(dueno, vista.Id);
            if (dias > 0)
            {
                (await dueno.DeleteAsync($"/api/v1/importaciones/{vista.Id}", Ct)).EnsureSuccessStatusCode();
                await SqlAsync($"UPDATE importaciones_inventario SET eliminada_en = now() - interval '{dias} days' WHERE id = '{vista.Id}'");
            }
            ids.Add(vista.Id);
        }

        await fixture.Servicios.GetRequiredService<PlanificadorTareas>().EjecutarMantenimientoAsync(Ct);

        foreach (var tabla in new[] { ("importaciones_inventario", "id"), ("importacion_filas", "importacion_id") })
        {
            var quedan = await SqlAsync($"SELECT count(*) FROM {tabla.Item1} WHERE {tabla.Item2} = '{ids[0]}'");
            Assert.Equal(0L, quedan);
            Assert.Equal(2L, await SqlAsync($"SELECT count(*) FROM {tabla.Item1} WHERE {tabla.Item2} IN ('{ids[1]}', '{ids[2]}')"));
        }
        Assert.Equal(["DIAS-0", "DIAS-14", "DIAS-16"], await ReferenciasAsync(dueno));
    }

    /// <summary>Las funciones de la base se saltan RLS: ellas mismas deben mirar de qué empresa es la importación.</summary>
    [Fact]
    public async Task LaFuncionDeLaBase_NoRetiraProductosDeOtraEmpresa()
    {
        using var dueno = await ClienteDuenoAsync();
        var otra = await fixture.CrearEmpresaAsync("Otra", Ct);
        var vista = await SubirAsync(dueno, Excel(Encabezados, ["MIO-1", "Uno", 1000, 2000, 4]), "mio.xlsx");
        await ConfirmarYEsperarAsync(dueno, vista.Id);

        await using var db = fixture.CrearImportacionDbContextApp(new Inventario.SharedKernel.Application.TenantContextSistema(otra.TenantId));

        Assert.Empty(await db.ProductosCreadosAsync(vista.Id, Ct));
        Assert.Equal(0, await db.RetirarProductosAsync(vista.Id, Ct));
        Assert.Equal(4m, (await ProductoAsync(dueno, "MIO-1")).Stock);
    }

    [Fact]
    public void MientrasSeGuarda_NoSePuedeEliminarNiDeshacer()
    {
        var importacion = ImportacionInventario.Crear(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "a.xlsx", DateTimeOffset.UtcNow);
        importacion.Confirmar(Guid.NewGuid(), null);

        Assert.Throws<DomainException>(() => importacion.Eliminar(Guid.NewGuid(), DateTimeOffset.UtcNow));
        Assert.Throws<DomainException>(importacion.Deshacer);
        Assert.Null(importacion.EliminadaEn);
    }

    // ---------- Ayudas ----------

    /// <summary>Usa los productos de las filas 7 a 12 de cada forma posible y edita uno sin usarlo.</summary>
    private async Task UsarAsync(EmpresaPrueba empresa, HttpClient dueno)
    {
        async Task<Guid> IdAsync(string referencia) => (await ProductoAsync(dueno, referencia)).Id;

        (await dueno.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();
        await LeerAsync<JsonElement>(await VenderAsync(dueno, await IdAsync("VENDIDO")), HttpStatusCode.Created);

        using var vendedor = fixture.CrearCliente(
            (await fixture.LoginAsync(await fixture.CrearVendedorAsync(empresa, Ct), empresa.DuenoPassword, Ct)).AccessToken);
        (await vendedor.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();
        await LeerAsync<JsonElement>(await vendedor.PostAsJsonAsync("/api/v1/ventas",
            CarteraTests.VentaCredito(await IdAsync("SOLICITADO"), 1, CarteraTests.ClienteNuevo("4400")), Ct), HttpStatusCode.Accepted);

        await LeerAsync<JsonElement>(await dueno.PostAsJsonAsync("/api/v1/compras/ordenes", new
        {
            proveedorId = await CatalogoTests.CrearProveedorAsync(dueno, "Proveedor"),
            lineas = new[] { new { productoId = await IdAsync("PEDIDO"), cantidad = 1m, costoUnitario = 1000m } },
        }, Ct), HttpStatusCode.Created);
        await LeerAsync<JsonElement>(await dueno.PostAsJsonAsync("/api/v1/inventario/conteos",
            new { nombre = "Conteo", alcance = "seleccion", productos = new[] { await IdAsync("CONTADO") } }, Ct), HttpStatusCode.Created);
        await LeerAsync<JsonElement>(await dueno.PostAsJsonAsync("/api/v1/inventario/ajustes",
            new { productoId = await IdAsync("AJUSTADO"), cantidadFinal = 5, motivo = "Conteo" }, Ct), HttpStatusCode.OK);

        var segundo = await SubirAsync(dueno, Excel(Encabezados, ["REIMPORTADO", "Con otro nombre", null, null, null]), "segundo.xlsx");
        await DuplicadosAsync(dueno, segundo.Id, "actualizar", null);
        await ConfirmarYEsperarAsync(dueno, segundo.Id);

        await LeerAsync<JsonElement>(await dueno.PatchAsJsonAsync("/api/v1/productos/lote",
            new { productoIds = new[] { await IdAsync("EDITADO") }, precioVenta = 3000m }, Ct), HttpStatusCode.OK);
    }

    private static Task<HttpResponseMessage> VenderAsync(HttpClient client, Guid productoId) => client.PostAsJsonAsync("/api/v1/ventas", new
    {
        lineas = new[] { new { productoId, cantidad = 1m } },
        pagos = new[] { new { metodoPago = "efectivo", valor = 8_000m } },
    }, Ct);

    private static async Task DuplicadosAsync(HttpClient client, Guid id, string accion, int? fila) =>
        await LeerAsync<JsonElement>(await client.PutAsJsonAsync($"/api/v1/importaciones/{id}/duplicados",
            new { accion, filas = fila is { } n ? new[] { n } : null }, Ct), HttpStatusCode.OK);

    private static async Task<List<string>> ReferenciasAsync(HttpClient client) =>
        [.. (await client.GetFromJsonAsync<PaginaDto<ProductoDto>>("/api/v1/productos?tamano=100", Ct))!.Items
            .Select(p => p.Referencia).Order(StringComparer.Ordinal)];

    private async Task<HttpClient> ClienteDuenoAsync(EmpresaPrueba? empresa = null)
    {
        empresa ??= await fixture.CrearEmpresaAsync("Repuestos", Ct);
        return fixture.CrearCliente((await fixture.LoginAsync(empresa.DuenoEmail, empresa.DuenoPassword, Ct)).AccessToken);
    }

    private async Task<HttpClient> ClienteSuperAdminAsync() =>
        fixture.CrearCliente((await fixture.LoginAsync(ApiFixture.SuperAdminEmail, ApiFixture.SuperAdminPassword, Ct)).AccessToken);

    private async Task<long> SqlAsync(string sql)
    {
        await using var conexion = new NpgsqlConnection(fixture.AdminConnectionString);
        await conexion.OpenAsync(Ct);
#pragma warning disable CA2100 // SQL fijo de la prueba; solo intercala ids y días.
        await using var cmd = new NpgsqlCommand(sql, conexion);
#pragma warning restore CA2100
        return await cmd.ExecuteScalarAsync(Ct) is long n ? n : 0;
    }

    private static async Task<T> LeerAsync<T>(HttpResponseMessage response, HttpStatusCode esperado)
    {
        Assert.True(response.StatusCode == esperado, $"{response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        Assert.True(response.StatusCode == estado, $"{response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        Assert.Equal(codigo, (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }
}

public sealed record ProductoConservadoDto(Guid Id, string Referencia, string? Nombre, string Motivo);

public sealed record PlanDeshacerDto(int Retirar, int Editados, int Conservar, int Actualizados, List<ProductoConservadoDto> Conservados);

public sealed record ImportacionDeshechaDto(ImportacionDto Importacion, int Retirados, int Conservados);

public sealed record ImportacionEliminadaDto(
    Guid Id, Guid EmpresaId, string Empresa, string NombreArchivo, string Estado, int TotalFilas, int ProductosCreados,
    DateTimeOffset CreadoEn, DateTimeOffset EliminadaEn, string? EliminadaPor, DateTimeOffset SeBorraEn);
