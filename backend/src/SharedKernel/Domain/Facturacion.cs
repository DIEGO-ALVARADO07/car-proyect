namespace Inventario.SharedKernel.Domain;

/// <summary>Topes tributarios que el sistema solo ADVIERTE (la aplicación no factura).</summary>
public static class Facturacion
{
    /// <summary>Resolución DIAN 000165 de 2023: desde 5 UVT la venta exige factura electrónica (RF-VEN-17).</summary>
    public const decimal UvtFacturaElectronica = 5m;
}
