using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;

namespace Inventario.Catalogo.Application;

internal static class CatalogoErrores
{
    public static readonly AppError SinEmpresa =
        AppError.Forbidden("catalogo.sin_empresa", "Esta operación la hace un usuario de una empresa.");

    public static readonly AppError CategoriaNoEncontrada =
        AppError.NotFound("categoria.no_encontrada", "La categoría no existe.");

    public static readonly AppError MarcaNoEncontrada =
        AppError.NotFound("marca.no_encontrada", "La marca no existe.");

    public static readonly AppError ProductoNoEncontrado =
        AppError.NotFound("producto.no_encontrado", "El producto no existe.");

    public static AppError CategoriaRepetida(string nombre) =>
        AppError.Conflict("categoria.nombre_en_uso", $"Ya existe la categoría '{nombre}' en ese nivel.");

    public static AppError MarcaRepetida(string nombre) =>
        AppError.Conflict("marca.nombre_en_uso", $"Ya existe la marca '{nombre}'.");

    public static AppError ReferenciaEnUso(string referencia) =>
        AppError.Conflict("producto.referencia_en_uso", $"Ya existe un producto con la referencia '{referencia}'.");

    public static AppError Datos(string entidad, DomainException ex) => AppError.Validation($"{entidad}.datos", ex.Message);
}
