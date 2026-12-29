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
    private const string Eliminadas = "/api/v1/admin/importaciones-eliminadas";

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
    public async Task Eliminar_SeLlevaLosProductosYElSuperAdminLosDevuelveComoEstaban()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteDuenoAsync(empresa);
        using var ajeno = await ClienteDuenoAsync();
        using var superAdmin = await ClienteSuperAdminAsync();
        await CatalogoTests.CrearProductoAsync(dueno, new { referencia = "YA-ESTABA", nombre = "Viejo", precioVenta = 5000m });
        var vista = await SubirAsync(dueno, Excel(Encabezados,
            ["NUEVO", "Sin uso", 1000, 2000, 4], ["VENDIDO", "Con una venta", 1000, 8000, 4], ["YA-ESTABA", "Actualizado", null, null, 9]), "eliminar.xlsx");
        await DuplicadosAsync(dueno, vista.Id, "actualizar", 4);
        await ConfirmarYEsperarAsync(dueno, vista.Id);
        var ruta = $"/api/v1/importaciones/{vista.Id}";
        // Trabajo hecho a mano después de importar: también tiene que volver.
        var proveedor = await CatalogoTests.CrearProveedorAsync(dueno, "Andes");
        await LeerAsync<JsonElement>(await dueno.PatchAsJsonAsync("/api/v1/productos/lote", new
        {
            productoIds = new[] { (await ProductoAsync(dueno, "NUEVO")).Id }, precioVenta = 3000m, proveedorId = proveedor,
        }, Ct), HttpStatusCode.OK);
        (await dueno.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();
        var venta = await LeerAsync<JsonElement>(await VenderAsync(dueno, (await ProductoAsync(dueno, "VENDIDO")).Id), HttpStatusCode.Created);
        var (nuevo, vendido) = (await ProductoAsync(dueno, "NUEVO"), await ProductoAsync(dueno, "VENDIDO"));

        await AssertProblemaAsync(await ajeno.DeleteAsync(ruta, Ct), HttpStatusCode.NotFound, "importacion.no_encontrada");
        var eliminados = await LeerAsync<ProductosEliminadosDto>(await dueno.DeleteAsync($"{ruta}?incluirUsados=true", Ct), HttpStatusCode.OK);

        Assert.Equal(new ProductosEliminadosDto(1, 1, 0), eliminados);
        Assert.Equal(["VENDIDO", "YA-ESTABA"], await ReferenciasAsync(dueno));
        var retirado = await ProductoAsync(dueno, "VENDIDO");
        Assert.Equal(("inactivo", 0m), (retirado.Estado, retirado.Stock));
        Assert.Equal(9m, (await ProductoAsync(dueno, "YA-ESTABA")).Stock); // no lo creó este archivo
        Assert.Equal(HttpStatusCode.OK, (await dueno.GetAsync($"/api/v1/ventas/{venta.GetProperty("id").GetGuid()}", Ct)).StatusCode);
        var salida = (await KardexAsync(dueno, retirado.Id))[0];
        Assert.Equal((-3m, 0m, "Se eliminó la importación eliminar.xlsx"), (salida.Cantidad, salida.SaldoResultante, salida.Motivo));

        // Para la empresa ya no existe.
        foreach (var oculta in new[] { ruta, $"{ruta}/filas", $"{ruta}/reporte", $"{ruta}/deshacer" })
            await AssertProblemaAsync(await dueno.GetAsync(oculta, Ct), HttpStatusCode.NotFound, "importacion.no_encontrada");
        foreach (var accion in new[] { "confirmar", "cancelar", "revalidar", "deshacer" })
            await AssertProblemaAsync(await dueno.PostAsync($"{ruta}/{accion}", null, Ct), HttpStatusCode.NotFound, "importacion.no_encontrada");
        await AssertProblemaAsync(await dueno.DeleteAsync(ruta, Ct), HttpStatusCode.NotFound, "importacion.no_encontrada");
        Assert.Equal(0, (await dueno.GetFromJsonAsync<PaginaDto<ImportacionDto>>("/api/v1/importaciones", Ct))!.Total);

        // Solo el Super Admin la ve y la reactiva.
        Assert.Equal(HttpStatusCode.Forbidden, (await dueno.GetAsync(Eliminadas, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dueno.PostAsync($"{Eliminadas}/{vista.Id}/reactivar", null, Ct)).StatusCode);
        var lista = await superAdmin.GetFromJsonAsync<PaginaDto<ImportacionEliminadaDto>>($"{Eliminadas}?empresaId={empresa.TenantId}", Ct);
        var eliminada = Assert.Single(lista!.Items);
        Assert.Equal((vista.Id, "eliminar.xlsx", "procesada", 2), (eliminada.Id, eliminada.NombreArchivo, eliminada.Estado, eliminada.ProductosCreados));
        Assert.StartsWith("Repuestos", eliminada.Empresa, StringComparison.Ordinal);
        Assert.Equal("Dueño de Repuestos", eliminada.EliminadaPor);
        Assert.Equal(TimeSpan.FromDays(15), eliminada.SeBorraEn - eliminada.EliminadaEn);
        Assert.Equal(new ProductosRestauradosDto(2, 0),
            await LeerAsync<ProductosRestauradosDto>(await superAdmin.PostAsync($"{Eliminadas}/{vista.Id}/reactivar", null, Ct), HttpStatusCode.OK));
        await AssertProblemaAsync(await superAdmin.PostAsync($"{Eliminadas}/{vista.Id}/reactivar", null, Ct), HttpStatusCode.NotFound, "importacion.no_eliminada");

        // Todo volvió: el mismo producto, con lo que se cambió a mano, su stock, su kardex, su búsqueda y su fila del archivo.
        var devuelto = await ProductoAsync(dueno, "NUEVO");
        Assert.Equal((nuevo.Id, 3000m, 4m, nuevo.Estado, "Andes"),
            (devuelto.Id, devuelto.PrecioVenta, devuelto.Stock, devuelto.Estado, devuelto.ProveedorPrincipalNombre));
        Assert.Equal("carga_inicial", Assert.Single(await KardexAsync(dueno, nuevo.Id)).Tipo);
        var rapida = await dueno.GetStringAsync("/api/v1/productos/buscar?q=NUEVO", Ct);
        Assert.Contains(nuevo.Id.ToString(), rapida, StringComparison.Ordinal);
        var otraVez = await ProductoAsync(dueno, "VENDIDO");
        Assert.Equal((vendido.Id, vendido.Estado, 3m), (otraVez.Id, otraVez.Estado, otraVez.Stock));
        var reactivada = (await dueno.GetFromJsonAsync<ImportacionDto>(ruta, Ct))!;
        Assert.Equal(("procesada", 2, 1), (reactivada.Estado, reactivada.ProductosCreados, reactivada.ProductosActualizados));
        Assert.Equal([nuevo.Id, vendido.Id], (await FilasAsync(dueno, vista.Id, "")).Take(2).Select(f => f.ProductoId!.Value));
        var plan = (await dueno.GetFromJsonAsync<PlanDeshacerDto>($"{ruta}/deshacer", Ct))!;
        Assert.Equal((1, 1), (plan.Retirar, plan.Conservar));

        // El Dueño ve en su bitácora quién la eliminó y quién la reactivó, y lo que pasó con el producto vendido.
        Assert.Equal(["reactivar", "eliminar", "estado_procesada", "estado_procesando"], await AccionesAsync(dueno, vista.Id));
        Assert.Equal([$"estado_{vendido.Estado}", "estado_inactivo"], (await AccionesAsync(dueno, vendido.Id)).Take(2));
    }

    [Fact]
    public async Task EliminarSinPedirlo_ConservaLoVendidoTalComoEsta()
    {
        using var dueno = await ClienteDuenoAsync();
        (await dueno.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();
        var vista = await SubirAsync(dueno, Excel(Encabezados, ["LIBRE", "Uno", 1000, 2000, 4], ["VENDIDO", "Dos", 1000, 8000, 4]), "a.xlsx");
        await ConfirmarYEsperarAsync(dueno, vista.Id);
        var antes = await ProductoAsync(dueno, "VENDIDO");
        await LeerAsync<JsonElement>(await VenderAsync(dueno, antes.Id), HttpStatusCode.Created);

        var eliminados = await LeerAsync<ProductosEliminadosDto>(await dueno.DeleteAsync($"/api/v1/importaciones/{vista.Id}", Ct), HttpStatusCode.OK);

        Assert.Equal(new ProductosEliminadosDto(1, 0, 1), eliminados);
        Assert.Equal(["VENDIDO"], await ReferenciasAsync(dueno));
        var despues = await ProductoAsync(dueno, "VENDIDO");
        Assert.Equal((antes.Estado, 3m), (despues.Estado, despues.Stock));
    }

    /// <summary>Lo normal después de eliminar: subir el archivo corregido, con las mismas referencias.</summary>
    [Fact]
    public async Task DespuesDeEliminar_ElArchivoCorregidoEntraYReactivarElViejoNoLoPisa()
    {
        using var dueno = await ClienteDuenoAsync();
        using var superAdmin = await ClienteSuperAdminAsync();
        (await dueno.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();
        var malo = await SubirAsync(dueno, Excel(Encabezados,
            ["REF-1", "Malo", 1, 2, 1], ["REF-2", "Solo en el malo", 1, 2, 1], ["VENDIDO", "Vendido", 1000, 8000, 4]), "malo.xlsx");
        await ConfirmarYEsperarAsync(dueno, malo.Id);
        await LeerAsync<JsonElement>(await VenderAsync(dueno, (await ProductoAsync(dueno, "VENDIDO")).Id), HttpStatusCode.Created);
        await LeerAsync<ProductosEliminadosDto>(await dueno.DeleteAsync($"/api/v1/importaciones/{malo.Id}?incluirUsados=true", Ct), HttpStatusCode.OK);

        var bueno = await SubirAsync(dueno, Excel(Encabezados, ["REF-1", "Bueno", 1000, 2000, 7], ["VENDIDO", "Vendido", 1000, 8000, 6]), "bueno.xlsx");
        Assert.Equal((1, 1), (bueno.FilasPendientes, bueno.FilasDuplicadas));
        Assert.Contains((await FilasAsync(dueno, bueno.Id, "&resultado=duplicada"))[0].Observaciones, o => o.Contains("está inactivo", StringComparison.Ordinal));
        await DuplicadosAsync(dueno, bueno.Id, "actualizar", null);
        await ConfirmarYEsperarAsync(dueno, bueno.Id);
        var vendido = await ProductoAsync(dueno, "VENDIDO");
        Assert.NotEqual("inactivo", vendido.Estado); // el Excel lo volvió a traer: queda en el inventario
        Assert.Equal(6m, vendido.Stock);

        var restaurados = await LeerAsync<ProductosRestauradosDto>(await superAdmin.PostAsync($"{Eliminadas}/{malo.Id}/reactivar", null, Ct), HttpStatusCode.OK);

        Assert.Equal(new ProductosRestauradosDto(2, 1), restaurados);
        var uno = await ProductoAsync(dueno, "REF-1");
        Assert.Equal(("Bueno", 7m), (uno.Nombre, uno.Stock));
        Assert.Equal("Solo en el malo", (await ProductoAsync(dueno, "REF-2")).Nombre);
        Assert.Equal(6m, (await ProductoAsync(dueno, "VENDIDO")).Stock); // ya estaba activo: no se le suma nada
        var reactivada = (await dueno.GetFromJsonAsync<ImportacionDto>($"/api/v1/importaciones/{malo.Id}", Ct))!;
        Assert.Equal((2, 1), (reactivada.ProductosCreados, reactivada.FilasOmitidas));
    }

    [Fact]
    public async Task VenderMientrasSeElimina_OSeVendeOSeBorraPeroNuncaLasDos()
    {
        using var dueno = await ClienteDuenoAsync();
        (await dueno.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct)).EnsureSuccessStatusCode();
        for (var i = 0; i < 6; i++)
        {
            var vista = await SubirAsync(dueno, Excel(Encabezados, [$"JUNTO-{i}", "Uno", 1000, 8000, 4]), "j.xlsx");
            await ConfirmarYEsperarAsync(dueno, vista.Id);
            var producto = await ProductoAsync(dueno, $"JUNTO-{i}");

            var vender = VenderAsync(dueno, producto.Id);
            var eliminar = dueno.DeleteAsync($"/api/v1/importaciones/{vista.Id}", Ct);
            await Task.WhenAll(vender, eliminar);

            var vendio = (await vender).StatusCode == HttpStatusCode.Created;
            var resultado = await LeerAsync<ProductosEliminadosDto>(await eliminar, HttpStatusCode.OK);
            Assert.True(vendio || (await vender).StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict, $"{(await vender).StatusCode}");
            Assert.Equal(vendio ? new ProductosEliminadosDto(0, 0, 1) : new ProductosEliminadosDto(1, 0, 0), resultado);
            Assert.Equal(vendio, (await ReferenciasAsync(dueno)).Contains($"JUNTO-{i}"));
        }
    }

    [Fact]
    public async Task EliminadaHaceMasDe15Dias_SeBorraSolaConLaCopiaDeSusProductos()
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

        foreach (var (tabla, columna, quedan) in new[]
            { ("importaciones_inventario", "id", 2L), ("importacion_filas", "importacion_id", 2L), ("importacion_productos_eliminados", "importacion_id", 1L) })
        {
            Assert.Equal(0L, await SqlAsync($"SELECT count(*) FROM {tabla} WHERE {columna} = '{ids[0]}'"));
            Assert.Equal(quedan, await SqlAsync($"SELECT count(*) FROM {tabla} WHERE {columna} IN ('{ids[1]}', '{ids[2]}')"));
        }
        Assert.Equal(["DIAS-0"], await ReferenciasAsync(dueno));
    }

    /// <summary>Las funciones de la base se saltan RLS: ellas mismas deben mirar de qué empresa es la importación.</summary>
    [Fact]
    public async Task LasFuncionesDeLaBase_NoTocanProductosDeOtraEmpresa()
    {
        using var dueno = await ClienteDuenoAsync();
        var otra = await fixture.CrearEmpresaAsync("Otra", Ct);
        var vista = await SubirAsync(dueno, Excel(Encabezados, ["MIO-1", "Uno", 1000, 2000, 4]), "mio.xlsx");
        await ConfirmarYEsperarAsync(dueno, vista.Id);

        await using var db = fixture.CrearImportacionDbContextApp(new Inventario.SharedKernel.Application.TenantContextSistema(otra.TenantId));

        Assert.Empty(await db.ProductosCreadosAsync(vista.Id, Ct));
        Assert.Equal(0, await db.RetirarProductosAsync(vista.Id, Ct));
        var eliminados = await db.EliminarProductosAsync(vista.Id, true, Guid.NewGuid(), Ct);
        Assert.Equal((0, 0, 0), (eliminados.Borrados, eliminados.Inactivados, eliminados.Conservados));
        var restaurar = await Assert.ThrowsAsync<PostgresException>(() => db.RestaurarProductosAsync(vista.Id, Guid.NewGuid(), Ct)); // ni la propia empresa
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, restaurar.SqlState);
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

    private static async Task<List<MovimientoDto>> KardexAsync(HttpClient client, Guid productoId) =>
        (await client.GetFromJsonAsync<PaginaDto<MovimientoDto>>($"/api/v1/productos/{productoId}/kardex", Ct))!.Items;

    private static async Task<List<string?>> AccionesAsync(HttpClient client, Guid entidadId) =>
        [.. (await client.GetFromJsonAsync<JsonElement>($"/api/v1/auditoria?entidadId={entidadId}", Ct))
            .GetProperty("items").EnumerateArray().Select(a => a.GetProperty("accion").GetString())];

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

public sealed record ProductosEliminadosDto(int Borrados, int Inactivados, int Conservados);

public sealed record ProductosRestauradosDto(int Restaurados, int SinRestaurar);

public sealed record ImportacionEliminadaDto(
    Guid Id, Guid EmpresaId, string Empresa, string NombreArchivo, string Estado, int TotalFilas, int ProductosCreados,
    DateTimeOffset CreadoEn, DateTimeOffset EliminadaEn, string? EliminadaPor, DateTimeOffset SeBorraEn);
