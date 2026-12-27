# Auditoría de código — 24 de diciembre de 2026

Alcance: los endpoints y cómo los usa la web, el código del backend y de la web, y la base de datos.
Método: lectura del código, comparación automática de las rutas de la API con las que llama la web, medición de consultas con 360.000 ventas de prueba y recorrido de las pantallas en el navegador como Dueño y como Vendedor.

**Resultado en una frase:** los permisos estaban bien, pero había acciones simultáneas que se registraban dos veces, pantallas que quedaban en blanco ante un error y varias llamadas por pantalla que ahora son una.

| | Antes | Después |
|---|---|---|
| Endpoints | 192 | 181 |
| Peticiones para abrir una ficha o una pantalla de administración | varias | 1 |
| Pruebas automáticas | 192 | 215, todas correctas |
| Primera página del historial de ventas (360.000 ventas) | 69,2 ms | 0,1 ms |

## 1. Endpoints

### Vulnerabilidades

- Todos los endpoints piden el permiso correcto. Lo que ve cada vendedor se decide en el servidor, no en la web.
- **Corregido:** las 12 descargas de Excel (hasta 50.000 filas) solo tenían el límite general de 600 peticiones por minuto, aunque cada una cuesta mucho más que una consulta. Ahora comparten el límite de archivos: 20 por minuto.
- **Corregido:** la importación mostraba al usuario el mensaje interno de la base de datos.

### Una pantalla, una petición

La web pedía por partes lo que una pantalla necesita. Ahora el endpoint llama a los casos de uso y devuelve todo junto; **cada parte llega solo si el usuario tiene permiso para verla** (`Api/Endpoints/PantallasEndpoints.cs`).

| Endpoint | Reúne |
|---|---|
| `GET /usuarios/gestion` | Usuarios, roles y sucursales |
| `GET /catalogo/opciones` | Categorías, marcas, plantilla de industria y proveedores |
| `GET /productos/{id}/ficha` | Producto, stock, proveedores, vehículos compatibles e historial de precios |
| `GET /proveedores/{id}/ficha` | Proveedor, sus marcas y sus productos |
| `GET /clientes/{id}/ficha` | Cliente y su cartera |
| `GET /empresa/ajustes` | Reglas, sucursales y política de crédito |
| `GET /notificaciones/reglas` | Reglas de avisos y consumo de WhatsApp |

También se empaquetaron acciones:

- `PUT /usuarios/{id}` guarda además el descuento máximo. Antes eran dos llamadas y la segunda podía fallar con la primera ya guardada.
- Iniciar o renovar la sesión devuelve el usuario con sus permisos.
- La venta trae sus devoluciones, y el crédito, sus recargos y recordatorios.

Salieron 19 endpoints que quedaron sin uso y entraron 8.

No se creó un endpoint genérico del tipo "consulte cualquier cosa": cada uno sirve a una pantalla y declara su permiso. Los genéricos son los que suelen dejar ver de más.

## 2. Fallos corregidos

| # | Gravedad | Fallo | Corrección |
|---|---|---|---|
| 1 | **Alta** | Dos acciones en el mismo instante se registraban las dos: aprobar dos veces un conteo ajustaba el stock dos veces; una solicitud se podía aprobar y rechazar a la vez, y una recepción, confirmar y descartar | Se bloquea la fila antes de leerla: gana la primera y la otra recibe un aviso |
| 2 | **Alta** | Dos recepciones del mismo producto a la vez perdían parte del costo promedio | El mismo bloqueo, sobre el producto |
| 3 | **Alta** | Web: si el servidor respondía con error, la pantalla quedaba en blanco (155 lecturas en 83 consultas) | Función `consulta`, usada en todas: muestra el mensaje del servidor |
| 4 | Media | Crear lo mismo dos veces a la vez daba error 500 | Responde 409 con un mensaje claro |
| 5 | Media | Un pago movido más de un año después del fin de la obligación no salía en el calendario | Sale en su nueva fecha |
| 6 | Media | El panel no mostraba al vendedor que solo tuvo devoluciones: el desglose no sumaba el total | Aparece |
| 7 | Media | Las listas de proveedores de los formularios se cortaban en 100 | Traen todos los activos |
| 8 | Baja | Después de las 7 p. m. los Excel llevaban la fecha de mañana | Usan la hora de Colombia |
| 9 | Baja | Un filtro inválido no decía qué valores sirven, y los enteros del Excel se veían como "120.000," | Corregidos |
| 10 | Baja | La ficha del producto le pedía agregar vehículos a quien no tiene permiso | Solo se lo pide a quien puede |

Los casos 1, 2 y 4 tienen pruebas que disparan las acciones en el mismo instante ([SimultaneidadTests.cs](../../backend/tests/Inventario.IntegrationTests/SimultaneidadTests.cs)); **fallaban con el código anterior**.

Fallos de sintaxis no hay: el proyecto compila con las advertencias como errores. En C# no quedó código sin usar, y la compilación de la web ahora falla si aparece.

## 3. Trabajo hecho dos veces

**Consultas**

- Obligaciones, solicitudes de crédito y conteos hacían de tres a seis consultas **por cada fila**. Ahora hacen las mismas para una fila que para cien.
- El panel consultaba dos veces los productos vendidos, y la venta a crédito leía varias veces la política y la usura. Ahora, una.
- El calendario cargaba todas las facturas viejas ya pagadas. Ahora, solo lo del rango.
- Ventas, cartera, historial de caja, gastos y auditoría pedían su lista dos veces al abrirse. Ahora, una.

**Código repetido**

- Un solo generador de Excel (había dos).
- Un solo lugar para validar a dónde entra la mercancía, a mano o con factura PDF.
- Un solo juego de filtros para cada listado y su Excel.
- Una sola función de filtros en la web (había diez copias) y un solo buscador de productos.

## 4. Base de datos

**Bien:** todas las tablas de negocio (65 tablas en total) tienen aislamiento por empresa; las que no lo tienen son catálogos comunes (festivos, usura, UVT, planes, permisos) y tablas de cuentas sin columna de empresa. No se encontraron datos huérfanos ni valores fuera de los límites que se agregaron.

**Índices.** Las pantallas filtran por empresa y fecha, pero los índices exigían además la sucursal o la caja. Medido con 360.000 ventas:

| Consulta | Antes | Después |
|---|---|---|
| Historial de ventas, primera página | 69,2 ms | 0,1 ms |
| Movimientos de caja del mes | 18,3 ms | 1,5 ms |
| Abonos del mes | 5,9 ms | 0,7 ms |
| Ventas del mes | 3,6 ms | 1,5 ms |

**Límites que faltaban.** Descuento máximo entre 0 y 100, precio del plan y valores devueltos sin negativos, y la llave foránea entre la devolución y la caja que la reembolsó. Se quitó un índice repetido.

**Documentación.** El script del esquema tenía columnas que no existen y le faltaban restricciones de once tablas. Se cargó en una base vacía y se comparó con la real: coinciden, salvo tres tablas previstas que todavía no se crean.

## 5. Recomendado

**Hecho después de la auditoría:** las importaciones grandes se guardan en segundo plano (decisión D-37). Antes, 20.000 filas se guardaban dentro de una sola petición de varios minutos, y Cloudflare corta las que pasan de unos 100 segundos.

**Corregido el 2026-12-25:** la búsqueda rápida de productos, la que se usa al vender (decisión D-38). Armaba y comparaba el texto de todo el catálogo en cada búsqueda. La auditoría no lo detectó porque midió con muchas ventas pero pocos productos. Medido con cinco empresas de 20.000 productos, con vehículos y referencias de proveedor:

| Consulta | Antes | Después |
|---|---|---|
| "pastillas spark 2012" | 4.657 ms | 4 ms |
| "bujía" | 2.005 ms | 15 ms |
| "pastilas freno sprak" (errores de tipeo) | 5.398 ms | 7 ms |
| "amortiguador logan trasera" | 4.897 ms | 5 ms |

Por la API, 436 búsquedas variadas: mediana de 22 ms, el 95 % en 59 ms o menos y la peor en 222 ms. Con ocho búsquedas a la vez, el 95 % en 72 ms o menos y la peor en 283 ms. El requisito RNF-REN-01 es 300 ms. Quince búsquedas comparadas con la consulta anterior dieron los mismos productos, en el mismo orden.

**Corregido el 2026-12-25:** editar un producto que otro cambió (decisión D-39). Si una recepción actualizaba el costo mientras alguien editaba la ficha, ganaba el último que guardaba. Ahora la API no guarda sobre datos viejos y la pantalla muestra qué cambió, sin perder lo escrito.

**Hecho el 2026-12-25:** los registros de paso ya no crecen sin límite (decisión D-40). Una vez al día se borran los avisos y envíos de más de 6 meses, los accesos vencidos hace más de 30 días y la auditoría de más de 5 años. En una prueba con medio millón de registros borró 81.000 en 2 segundos.

**Corregido el 2026-12-27:** inventario quieto y la agenda de cobro cargaban todo de una vez; ahora van por páginas. Medido con 20.000 productos, 300.000 ventas y 3.755 créditos por cobrar:

| Pantalla | Antes | Después |
|---|---|---|
| Inventario quieto, 90 días (18.339 productos) | 4.664 KB en 254 ms | 12 KB en 179 ms |
| Agenda de cobro (3.755 créditos) | 2.026 KB en 181 ms | 11 KB en 137 ms |

Los datos, los totales y el Excel son los mismos que antes.

**Sin hacer**, en orden de importancia:

1. El panel suma en memoria las ventas de los dos periodos que compara. Con muchos datos conviene sumarlas en la base o crear `resumenes_diarios`.
2. El mismo aviso en los demás formularios (clientes, proveedores, órdenes, obligaciones): allí todavía gana el último que guarda.
3. Nombres distintos para lo mismo: inactivar, desactivar, suspender.

La lectura de la zona horaria y de la sucursal se repite en varios módulos a propósito: cada módulo no depende de los demás.

## 6. Qué no cubrió

- En el backend quedaron sin leer a fondo la lectura del Excel de importación, el envío por Twilio y Firebase, los trabajos programados y los registros internos de caja y kardex. Las pruebas automáticas los ejercitan, con Twilio y Firebase simulados.
- No hubo prueba de carga con muchos usuarios a la vez.
- Los tiempos son de un computador de desarrollo; en el servidor serán otros.
