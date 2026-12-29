# Manual de usuario

Para quienes usan el sistema en el día a día: **vendedores** y **Dueño**. Explica cada tarea paso a paso y sus reglas.

> **Estado (diciembre de 2026):** todo lo de este manual se hace en la web. El menú lateral se agrupa por secciones (Ventas, Crédito, Inventario, Compras, Dinero, Administración); **Mi cuenta** y **Ajustes del negocio** están en el menú de la cuenta, arriba a la derecha, junto a la **campanita**. El Super Admin tiene su propia sección (Plataforma), descrita en el manual de administrador. Entre paréntesis va la operación de la API correspondiente, útil para soporte o integraciones.

---

## 1. Conceptos básicos

| Término | Significado |
|---|---|
| Empresa | Su negocio. Nadie de otra empresa ve sus datos |
| Sucursal | Punto de venta o bodega. El stock y las cajas son por sucursal |
| Caja / sesión de caja | Cada vendedor abre **su** caja al empezar el día y la cierra con el arqueo |
| Kardex | Historia de cada entrada y salida de un producto. No se edita ni se borra |
| Producto pendiente | Le faltan datos (nombre, precio, categoría…): no se puede vender hasta completarlo |
| Crédito | Venta que el cliente paga en cuotas |
| Abono | Pago de un cliente a su crédito; se aplica a la cuota más antigua |
| Gestión de cobro | Cada contacto con el cliente para cobrar (llamada, WhatsApp, visita…) |
| Campanita | Centro de notificaciones de cada usuario |

### Lo que ve cada rol

- **Vendedor:** vende, maneja su caja, consulta productos y stock, registra clientes, abonos, gestiones y gastos, y ve el calendario. No ve costos ni márgenes.
- **Dueño:** todo lo anterior, más catálogo, precios, inventario, compras, cartera, finanzas, configuración y auditoría.

---

## 2. Iniciar y cerrar sesión

### Primera vez: crear la contraseña

El Dueño crea su usuario y a usted le llega un correo "te invitó: crea tu contraseña".

1. Abrir el enlace del correo (sirve una sola vez y vence en 72 horas).
2. Escribir la contraseña: al menos 8 caracteres, con letras y números (`POST /api/v1/auth/activar`).
3. Queda con la sesión iniciada. Si el enlace venció, pedirle al Dueño que reenvíe la invitación.

### Entrar y salir

1. Ingresar correo y contraseña (`POST /api/v1/auth/login`).
2. La sesión se mantiene sola mientras se use (hasta 7 días). Al terminar, **cerrar sesión** (`POST /api/v1/auth/logout`), sobre todo en equipos compartidos.
3. Tras 5 contraseñas erradas la cuenta se bloquea 15 minutos.

### Olvidé mi contraseña

1. Escribir el correo en "Olvidé mi contraseña" (`POST /api/v1/auth/recuperar`). Por seguridad, la respuesta es la misma aunque el correo no exista.
2. Abrir el enlace del correo "Restablece tu contraseña" (vence en 1 hora y sirve una sola vez) y escribir la nueva (`POST /api/v1/auth/restablecer`).
3. Se cierran todas las sesiones abiertas: volver a entrar con la contraseña nueva.

### Cambiar la contraseña

En el menú de la cuenta (arriba a la derecha) → **Mi cuenta** → **Cambiar la contraseña**: la actual, la nueva y repetirla (`POST /api/v1/auth/cambiar-password`). Se cierran las sesiones: volver a entrar con la nueva.

---

## 3. Caja

### Abrir la caja (al empezar el día)

1. Contar el efectivo con que se arranca (la base).
2. En el menú, **Mi caja**: escribir la base inicial y pulsar **Abrir caja** (`POST /api/v1/caja/sesiones`, `montoApertura`).
3. Sin caja abierta no se puede vender, recibir abonos ni pagar gastos en efectivo.

### Durante el día

- **Retiro** (por ejemplo, llevar efectivo al banco) u **Otro ingreso** de dinero que no es venta: botones de **Mi caja**, con el valor, el método y el motivo (`POST /api/v1/caja/sesiones/{id}/movimientos`). No se puede retirar más efectivo del que hay.
- **Consultar la caja**: **Mi caja** muestra la base, el efectivo esperado, lo recibido por cada otro método y el libro con cada movimiento; los que restan salen en rojo (`GET /api/v1/caja/sesiones/actual`).

### Cajas anteriores

En **Mi caja**, el botón **Mis cajas anteriores** (o **Historial de cajas** para quien supervisa, que ve las de todos) lista cada caja con la base, el efectivo esperado, lo contado y la diferencia, con filtros por fechas, estado y usuario. Al abrir una se ven su arqueo, la justificación de la diferencia, los totales por método y el libro de movimientos (`GET /api/v1/caja/sesiones`).

### Cerrar la caja (arqueo)

1. Contar el efectivo de la caja.
2. En **Mi caja**, **Cerrar caja** y escribir lo contado (`POST /api/v1/caja/sesiones/{id}/cerrar`, `efectivoContado`).
3. La pantalla muestra al instante el faltante o el sobrante contra lo esperado. **Si hay diferencia, hay que escribir la justificación** (el botón no se activa sin ella); al Dueño le llega un aviso.

---

## 4. Ventas

### Vender de contado

En el menú, **Nueva venta** (o el botón del mismo nombre en **Mi caja**). Si la caja no está abierta, la pantalla lo avisa con un enlace para abrirla.

1. Escribir en el buscador la referencia, el nombre, la marca, el vehículo o la referencia del proveedor; la búsqueda tolera errores de escritura y tildes (`GET /api/v1/productos/buscar?q=`). Elegir el producto de la lista (Enter toma el primero). Si se elige otra vez, suma una unidad. Los productos sin precio o inactivos aparecen pero no se pueden elegir.
2. En la tabla ajustar la **cantidad** y el **descuento** en pesos de cada línea; hay además un **descuento general**. El vendedor tiene un **% máximo** de descuento que fija el Dueño. Si se pide más de lo que hay en stock, sale un aviso amarillo.
3. **Pago**: por defecto todo en efectivo. Con **Pagar con otro método** se agrega transferencia, Nequi, Daviplata, tarjeta u otro con su valor y referencia; el primer método toma automáticamente lo que falta para el total. En **Recibido en efectivo** se escribe lo que entrega el cliente y la pantalla muestra el **cambio**.
4. El cliente es opcional en contado. Si la venta llega a **5 UVT** o más, queda marcada como "requiere factura electrónica".
5. **Registrar venta** (`POST /api/v1/ventas`). Se descuenta el stock, entra a la caja, se asigna el número consecutivo y se abre el detalle de la venta, que se puede **imprimir**.

> Si el producto no tiene stock, la venta se rechaza (salvo que el Dueño permita vender sin stock).

### Vender a crédito

En **Nueva venta**, agregar los productos y elegir **Crédito** arriba del resumen.

1. Buscar el **cliente** por nombre o documento, o crearlo con el botón de persona nueva (documento, nombre, teléfono y WhatsApp). Debe **autorizar el uso de sus datos** (ver [Clientes](#clientes)). Si le falta, al registrar la venta el sistema avisa y abre su ficha para pedírsela; la venta no se pierde. El lápiz junto al cliente también la abre.
2. Indicar la cuota inicial (opcional, entra a la caja), el número de cuotas, la frecuencia y la fecha del primer vencimiento. Debajo aparece solo el **plan de cuotas** con el interés y el total a pagar (`POST /api/v1/cartera/simulacion`).
3. **Registrar venta** (`POST /api/v1/ventas` con `tipo = credito`).
4. Si es el **primer crédito** del cliente y el Dueño exige aprobación, queda una **solicitud** pendiente: al Dueño le llega el aviso y al vendedor la respuesta. Al aprobarla se registra la venta. El vendedor puede retirar su solicitud mientras esté pendiente. En la web, **Solicitudes de crédito** muestra las pendientes con el cliente, los productos y el plan: el Dueño pulsa **Aprobar y registrar la venta** o **Rechazar** (con motivo); el vendedor ve las suyas y puede **Retirar la solicitud**.
5. No se le da otro crédito a un cliente en mora ni por encima de su cupo (el Dueño sí puede).

### Anular una venta (Dueño)

En **Ventas** abrir la venta y pulsar **Anular**, con el motivo (`POST /api/v1/ventas/{id}/anular`). Devuelve el stock y registra la salida del dinero. Una venta a crédito solo se anula si no tiene abonos, y una con devoluciones ya no se anula.

### Consultar las ventas

**Ventas** lista las ventas con filtros por número, fechas, tipo, estado y factura (`GET /api/v1/ventas`). El vendedor ve las suyas; el Dueño, todas. Al pulsar una se abre su detalle: cliente, productos, pagos, totales (el margen solo con permiso de ver costos) y sus devoluciones.

### Devolución de productos (Dueño)

Cuando el cliente devuelve una parte o todo: en el detalle de la venta, **Devolución** (`POST /api/v1/ventas/{id}/devoluciones`):

1. Escribir la cantidad que devuelve de cada producto (no deja poner más de lo que queda por devolver) y el motivo; la pantalla muestra el valor aproximado.
2. Indicar si el producto **vuelve al stock** (en buen estado) o no (dañado: no vuelve y su costo es pérdida).
3. El dinero:
   - **Contado**: sale de su caja abierta (efectivo por defecto o el método que se elija; en efectivo, no más de lo que hay en la caja).
   - **Crédito**: baja lo que el cliente debe; si ya había pagado más de lo que queda, la diferencia se le devuelve por la caja.
4. No se puede devolver más de lo vendido, y una venta con devoluciones ya no se anula: si falta algo, se registra otra devolución.

### Factura manual (Dueño)

En el detalle de la venta, **Copiar** deja en el portapapeles el cliente, los productos, los totales y los pagos, listos para pegar en Excel o en el programa de facturación. **PDF** descarga el mismo detalle (`GET /api/v1/ventas/{id}/pdf`), sin costos, para enviarlo o guardarlo. No es una factura electrónica ni la reemplaza.

Mientras no haya facturación electrónica integrada, la factura se emite por fuera y aquí se registra su número: en el detalle de la venta, **Registrar factura** (`PUT /api/v1/ventas/{id}/facturacion`). En **Ventas**, el filtro **Factura → Por facturar** muestra las que faltan.

---

## 5. Clientes y cartera (créditos)

### Clientes

En el menú, **Clientes**: buscar por nombre o documento y **Cliente nuevo** (`GET` y `POST /api/v1/clientes`). Al abrir uno se ven sus datos y autorizaciones (**Editar**, `PUT /api/v1/clientes/{id}`) y, en el recuadro **Crédito**, si puede comprar a crédito y su cupo (0 = sin tope); el Dueño los cambia y pulsa **Guardar crédito** (`PUT /api/v1/clientes/{id}/credito`). Con permiso de cartera aparecen además cuánto debe, sus créditos activos, el cupo disponible y la lista de sus créditos.

**Autorizaciones.** Antes de guardar los datos de una persona, léale o muéstrele el texto que aparece en el formulario:

1. Marque **El cliente autoriza el uso de sus datos** solo si aceptó. La casilla empieza vacía; sin ella no puede comprar a crédito.
2. Marque por dónde acepta que le recuerden sus pagos: **WhatsApp**, **Llamada** o **Correo**. Para marcar un canal, primero hay que escribir el número o el correo.
3. Si cambia el número o el correo de un canal marcado, confirme con el cliente que también lo autoriza ahí.
4. Si el cliente retira la autorización, desmárquela y guarde: se apagan también los canales.

**Ver autorizaciones**, en la ficha, muestra cada una con su fecha, quién la registró, los números autorizados y el texto que se le mostró (`GET /api/v1/clientes/{id}/autorizaciones`). No se pueden cambiar ni borrar. Si el cliente firmó un formato en papel, guárdelo: el sistema no lo archiva.

### Cartera

En el menú, **Cartera**. Las fechas se escriben día/mes/año (por ejemplo 18/12/2026) o se eligen en el calendario.

- **Ver la cartera**: saldo, próxima cuota, días de mora, estado y responsable, con filtros por estado y mora mínima; el botón **Excel** descarga la lista con los mismos filtros (`GET /api/v1/cartera/creditos`). Al pulsar un crédito se abre su detalle: saldo, lo vencido, el plan de cuotas (las vencidas en rojo), los abonos y las gestiones. **Ficha del cliente**: todos sus créditos, cuotas, abonos y gestiones (`GET /api/v1/clientes/{id}/ficha`).
- **Registrar un abono**: en el crédito, **Registrar abono**, con la caja abierta: valor (el botón **Lo vencido** lo llena con lo que está en mora) y método (`POST /api/v1/cartera/creditos/{id}/abonos`). Se aplica a la cuota más antigua y no puede superar el saldo. Al guardar aparece el **comprobante**.
- **Registrar una gestión de cobro**: en el crédito, **Registrar gestión**: canal, resultado (contactado, no contesta, promete pagar…) y, si promete pagar, fecha y valor (`POST /api/v1/cartera/creditos/{id}/gestiones`). El sistema **advierte** si es fuera del horario de la Ley 2300 (L–V 7 a. m.–7 p. m., sáb. 8 a. m.–3 p. m., nunca domingos ni festivos), si ya se contactó al cliente ese día o esa semana, por cualquier canal y por cualquiera de sus créditos, o si no autorizó ese canal. No cuentan atenderlo en la tienda ni los intentos en los que no contestó o el número estaba errado. La advertencia no impide guardar.
- **Agenda de cobro del día** (botón **Agenda de cobro** en Cartera, `GET /api/v1/cartera/agenda`): primero los clientes que prometieron pagar hoy y luego los créditos con cuotas vencidas (más días de mora primero), con su teléfono, el valor vencido y la última gestión. Cada uno tiene botones para llamar, escribir por WhatsApp (si lo autorizó) y abrir el crédito; si no autorizó llamadas de cobro, lo dice. Se muestran de a 20.
- **Comprobante del abono** (sale solo al registrar el abono y con el ícono de recibo junto a cada abono; `GET /api/v1/cartera/abonos/{id}/comprobante`): texto con **Copiar** y un botón **WhatsApp** que abre el chat con el cliente y el comprobante listo para enviar.
- **Recargos por mora**: si la política los tiene, el sistema los aplica solo cuando una cuota pasa los días de gracia (y cada mes si son mensuales); suben la cuota y el saldo. Se ven al final del detalle del crédito. El Dueño puede **condonar** uno que no se haya pagado, con motivo (botón **Condonar**).
- **Recordatorios automáticos**: si el Dueño los activó, el sistema le escribe al cliente por WhatsApp antes del vencimiento, el día del vencimiento y en mora (uno por semana como máximo). A una persona le llega máximo un mensaje al día aunque tenga varios créditos, y ninguno si esa semana ya la contactaron por otro canal. En el detalle del crédito, **Recordatorios por WhatsApp** muestra cada uno con su estado y, si no se envió, por qué (sin autorización, ya se le contactó, fuera de horario, festivo, tope del plan…); el ícono de chat muestra el mensaje.

---

## 6. Productos e inventario

### Consultar (todos)

- En **Productos**: buscar, filtrar por estado y descargar en Excel (`GET /api/v1/productos`). Al pulsar uno se abre su **ficha**: stock (en rojo si está en el mínimo o por debajo), precio, costo y margen (con permiso), categoría, marca, ubicación, los datos propios de la industria, sus proveedores y el **kardex** con filtro por tipo de movimiento y Excel. En repuestos, también los vehículos compatibles.
- El vendedor no ve costos ni márgenes.

### Catálogo (Dueño)

- **Crear o editar** productos: botón **Producto nuevo** en Productos o **Editar** en la ficha. Las categorías y marcas nuevas se crean con el **+** junto a cada lista. Si faltan datos, el producto queda **pendiente** (la ficha dice qué le falta) y se completa luego.
- **Si el producto cambió mientras usted lo editaba** (otra persona o una recepción de mercancía), al guardar aparece un aviso con lo que cambió y todavía no se guarda nada. Lo que usted escribió sigue ahí y los demás datos ya aparecen actualizados. Si los dos cambiaron lo mismo, por ejemplo el precio, queda el suyo; el botón **Usar** pone el otro. Revise y pulse **Guardar** de nuevo.
- **Inventario valorizado**: botón en Productos, descarga el Excel con stock × costo promedio y a precio de venta (solo con permiso de ver costos).
- **Precios**: cada cambio de precio o costo queda en el historial. Cambiar precio, nombre o estado avisa a los vendedores.
- **Proveedores del producto**: en la ficha, **Agregar proveedor**: varios por producto, uno principal (a quien se le pide), con su referencia, costo y días de entrega. Sin proveedor, el producto no entra en las órdenes de compra.
- **Compatibilidades** (repuestos): en la ficha del producto, **Vehículos compatibles → Agregar vehículo** con marca, línea, años y motor; se corrigen o quitan con los íconos. Con ellos el producto aparece al buscar por carro ("pastillas spark 2015").
- **Historial de precio y costo**: al final de la ficha (con permiso de ver costos), cada cambio con su fecha y si fue a mano, por importación o por una recepción de compra.
- **Categorías y marcas** (botón en Productos): subcategorías, renombrar, inactivar o reactivar categorías (no se borran) y crear o renombrar marcas.
- Al **agregar un proveedor** a un producto, la web sugiere los que ya manejan su marca.
- **Inactivar** (botón en la ficha) retira el producto sin borrar su historia; **Reactivar** lo devuelve.

### Importar el inventario desde Excel (Dueño)

En el menú, **Inventario → Importar Excel**.

1. **Plantilla**: descarga el Excel con las columnas de su tipo de negocio (`GET /api/v1/importaciones/plantilla`). También sirve el Excel propio si los encabezados se parecen (Referencia, Nombre, Precio, Cantidad…).
2. **Subir el Excel** (máx. 10 MB y 20.000 filas; `POST /api/v1/importaciones`). Todavía no se guarda nada.
3. Revisar la **vista previa**: arriba, cuántas filas están **listas**, **pendientes** (les faltan datos), **repetidas** (la referencia ya existe) y **con error**; al pulsar una tarjeta, la tabla muestra solo esas filas con sus observaciones. Si un proveedor del archivo no existe, se avisa: créelo en Proveedores y pulse **Validar de nuevo**.
4. Decidir qué hacer con las **repetidas**, todas a la vez o fila por fila: **No importar** (lo que viene por defecto), **Actualizar el existente** o **Crear otro producto**.
5. **Confirmar e importar**. Las filas se guardan en segundo plano y la pantalla muestra cuántas van; **puede salir o cerrar la aplicación**, que la importación sigue sola (20.000 filas tardan varios minutos). Para ver cómo va, vuelva a **Importar Excel**. Cada fila se guarda por separado: si una falla, las demás siguen. Las cantidades entran al kardex como carga inicial. **Descartar** no guarda nada.
6. Al terminar se ven los productos creados y actualizados, el **Reporte de filas con problemas** (Excel) y el botón **Completar los pendientes**.

**Deshacer una importación** (por ejemplo, si subió el archivo equivocado): abra la importación guardada y pulse **Deshacer la importación**. Antes de confirmar verá cuántos productos se retiran y cuáles se conservan.

- Se retiran los productos que creó ese archivo y que nadie ha usado, con sus cantidades. Si a alguno le cambió datos a mano, esos cambios se pierden (la pantalla dice cuántos son).
- Se conservan los que ya tienen ventas, solicitudes de crédito, compras, conteos u otros movimientos.
- Los productos que ya existían y el archivo **actualizó** se quedan con los datos nuevos: eso no se puede devolver.
- El archivo vuelve a quedar **sin confirmar**: puede importarlo otra vez, descartarlo o eliminarlo.

**Eliminar una importación:** el botón de la papelera en la lista, o **Eliminar** dentro de la importación. Se borran el archivo **y los productos que cargó**, con sus cantidades.

- Si alguno **ya se usó** (por ejemplo, se vendió), la pantalla avisa cuáles son y por qué. Solo se borran si marca **Borrarlos también**: quedan inactivos y en cero, así que no se venden ni cuentan en el inventario, y las ventas y compras ya hechas no cambian. Sin marcarla, se quedan como están.
- Los productos que ya existían y el archivo solo **actualizó** se quedan.
- Después puede subir el archivo corregido con las mismas referencias. Si trae un producto que quedó inactivo, elija **Actualizar el existente** y vuelve a quedar activo.
- Si se arrepiente, tiene **15 días** para pedirle al administrador de la plataforma que la recupere, con sus productos; después se borra del todo.

**¿Eliminar o deshacer?** Eliminar es para un archivo que no debió subirse. Deshacer también retira los productos, pero deja el archivo **sin confirmar** para importarlo otra vez.

**Pendientes** (botón en Productos): la lista de productos que no se pueden vender, con el resumen arriba y, en rojo, lo que le falta a cada uno. Se completan de dos formas (`PATCH /api/v1/productos/lote`):

- **Uno por uno, en la tabla:** se pulsa el producto y se escriben ahí mismo el nombre, la categoría, el proveedor, el precio y el costo. **Enter** guarda y abre el siguiente, **Esc** descarta, y al pulsar otro producto se guarda el anterior.
- **Varios a la vez, con el formulario de arriba:** se marcan los productos, y lo que se llene se aplica a todos los marcados.

Los que quedan completos salen de la lista y ya se pueden vender. Si otra persona cambió el producto mientras tanto, no se guarda encima: aparece un aviso con lo que cambió.

### Conteo físico

En el menú, **Conteos físicos**.

1. **El Dueño crea el conteo** con **Nuevo conteo** (`POST /api/v1/inventario/conteos`): sucursal, nombre, qué se cuenta (todo, una categoría con sus subcategorías, una ubicación como "Estante 1" o una selección de productos) y a quién se le asigna. El sistema guarda el stock de ese momento.
2. **Quien lo tiene asignado cuenta** sin ver el stock del sistema:
   - en la pantalla del conteo, escribiendo cada cantidad y pulsando **Guardar** (hay un buscador para encontrar el producto) (`PUT /api/v1/inventario/conteos/{id}/cantidades`), o
   - con Excel: **Lista en Excel** (`GET .../excel`), llena la columna "Cantidad contada" y la sube con **Subir Excel lleno** (`POST .../excel`). Lo que no se pudo leer vuelve con el número de fila.
   - Puede corregir mientras el conteo esté abierto y, al final, pulsa **Terminé de contar** (`POST .../terminar`).
3. **El Dueño revisa** las diferencias (sistema contra contado, las filas con diferencia en rojo) y pulsa **Aprobar y ajustar el stock** (`POST .../aprobar`): cada diferencia queda en el kardex como ajuste de conteo. También puede **Contar de nuevo** o **Cancelar el conteo**.

Se puede seguir vendiendo mientras se cuenta: el ajuste es la diferencia entre lo contado y el stock del momento en que se creó el conteo, así que las ventas de ese rato no se pierden.

### Ajustar el stock (Dueño)

En la ficha del producto, **Ajustar stock**: **Hay en total** (lo que hay de verdad) o **Sumar o restar** (la diferencia), y el motivo (`POST /api/v1/inventario/ajustes`). No deja el stock en negativo y queda en el kardex.

### Inventario quieto

En el menú, **Inventario quieto**: los productos con stock que no se venden hace 30, 60, 90, 180 o 365 días (o nunca), con cuánta plata hay quieta al costo (`GET /api/v1/inventario/sin-movimiento`). La lista va de a 50; los totales de arriba y el Excel son de todos los productos.

---

## 7. Compras y proveedores (Dueño)

**Proveedores** (menú): buscar, **Proveedor nuevo**, editar e inactivar o reactivar (no se borran). Al pulsar uno se abre su **ficha**: sus datos, las **marcas que maneja** (para sugerirlo en los productos de esas marcas; se cambian y se pulsa **Guardar marcas**) y los **productos que surte**, agrupados por marca. Los **días de crédito** de cada uno fijan cuándo se le paga cada compra (0 = de contado).

En el menú, **Compras**, con tres pestañas:

1. **Faltantes**: productos con stock en el mínimo o por debajo, agrupados por proveedor, con la cantidad sugerida. Llegan todos marcados: se desmarca lo que no se quiere pedir y se ajusta la cantidad. **Generar órdenes** crea una orden en borrador por proveedor; **Excel** descarga lo marcado (`/api/v1/compras/faltantes`).
2. **Órdenes de compra**: también **Orden nueva** a mano (proveedor, productos, cantidades y costo). En la orden en borrador, **Editar** cambia la fecha, las notas, los productos, cantidades y costos. En la orden: **Marcar como enviada**, **Excel para el proveedor**, **Cancelar la orden** (si no ha llegado nada) y **Recibir mercancía**, que carga lo pendiente de la orden en una recepción en revisión.
3. **Recepciones** de mercancía:
   - Desde una orden (botón **Recibir mercancía**), total o parcial.
   - **Recepción sin orden**: proveedor, número de factura y lo que llegó.
   - **Cargar factura PDF**: elegir el proveedor y subir el PDF (`POST /api/v1/compras/recepciones/factura-pdf`). El sistema lee número, fecha, totales y líneas; lo que no pudo leer queda marcado para revisarlo. Las facturas escaneadas o en foto todavía no se leen: se escriben las líneas a mano.
4. **Revisión**: antes de guardar se revisa cada línea: cantidad, costo (en naranja si sube frente al costo promedio de hoy), **precio de venta** (con el anterior debajo si cambia) y margen; se desmarca lo que no llegó, se asigna el producto a las líneas de la factura que no se reconocieron y se pueden agregar productos. **Guardar borrador** guarda sin efecto. Nada cambia hasta **Confirmar recepción** (`/confirmar`): entonces suma el stock, actualiza el costo promedio y los precios, y agenda el pago al proveedor según sus días de crédito (60 por defecto). **Descartar** la borra sin dejar ningún efecto.

---

## 8. Gastos y calendario de pagos

- **Gastos** (menú): con permiso de configurar la empresa, el botón **Categorías** crea, renombra, desactiva o reactiva las categorías de gasto. La lista del mes en curso con su total; se filtra por fechas y categoría y se descarga en **Excel**. **Registrar gasto**: categoría, descripción, valor, método y fecha (`POST /api/v1/gastos`). En efectivo, **Sale de mi caja abierta** viene marcado: sale de la caja (no más de lo que hay). El Dueño crea categorías nuevas con el **+**. El vendedor ve solo sus gastos.
- **Pagos del negocio** (botón en Calendario, Dueño): pagos únicos o recurrentes (arriendo, servicios, nómina…) con categoría, monto, **Se paga** (una vez, cada semana, quince días, mes, dos o tres meses, año), primer vencimiento, fecha final opcional, proveedor, días de aviso y aviso por WhatsApp (`/api/v1/calendario/obligaciones`). Se pueden editar y desactivar (deja de generar vencimientos; lo pagado se conserva). Las facturas de proveedores recibidas a crédito aparecen solas.
- **Calendario** (menú): **Próximos 30 días** (lo vencido y lo pendiente) o **Por mes** con flechas para cambiar de mes; arriba, lo vencido, lo por pagar y lo pagado; abajo, cada pago agrupado por día, con los vencidos en rojo (`GET /api/v1/calendario?mes=`, `/proximos`).
- **Pagar** abre el valor, el método y la fecha del pago, y queda como gasto. En los tres puntos: **Cambiar monto o fecha** de ese vencimiento solamente, o **Esta vez no se paga** (queda omitido).
- Avisos: pago próximo (N días antes) y pago vencido, en la campanita y, si se configuró, por WhatsApp.

---

## 9. Finanzas (Dueño)

- **Panel** del día, la semana, el mes o un rango: ventas, margen, gastos, utilidad y flujo de efectivo, comparados con el periodo anterior (`GET /api/v1/finanzas/panel`).
- **Flujo de caja en Excel**: botón **Flujo de caja (Excel)** en Inicio, del periodo elegido: resumen, por día y cada movimiento (`GET /api/v1/finanzas/flujo-caja/excel`).
- Avisos automáticos: **día sin ganancia** y **resumen** semanal o mensual.

---

## 10. Exportar a Excel

Cada listado se descarga en Excel con **los mismos filtros** que tenga puestos (hasta 50.000 filas; para más, acotar las fechas). Las fechas salen en la hora de la empresa.

| Qué | Quién | Detalle |
|---|---|---|
| Productos (`/api/v1/productos/excel`) | Todos | Costo y margen solo para quien puede ver costos |
| Inventario valorizado (`/api/v1/inventario/valorizado/excel`) | Dueño | Stock × costo promedio y a precio de venta, con totales |
| Kardex de un producto (`/api/v1/productos/{id}/kardex/excel`) | Todos | |
| Ventas (`/api/v1/ventas/excel`) | Todos | El vendedor descarga solo las suyas |
| Cartera (`/api/v1/cartera/creditos/excel`) | Quien ve la cartera | Incluye la hoja **Por edades** (al día, 1–30, 31–60, 61–90 y más de 90 días de mora) |
| Gastos (`/api/v1/gastos/excel`) | Todos | El vendedor, solo los suyos; al final el total |
| Faltantes y flujo de caja | Dueño | Ver las secciones de compras y finanzas |
| Inventario quieto (`/api/v1/inventario/sin-movimiento/excel?dias=90`) | Dueño | Productos con stock que no se venden hace N días o nunca, con el dinero que hay en ellos |

## 11. Notificaciones

| Tarea | Cómo |
|---|---|
| Recibirlas en el navegador | En **Mi cuenta → Notificaciones**, encender **Avisos en este navegador** y aceptar el permiso que pide el navegador. Llegan aunque la pestaña esté cerrada, según lo marcado en la columna **Push**; al pulsar una se abre lo que avisa. Al cerrar sesión dejan de llegar y al volver a entrar se reactivan solas. Si el interruptor está apagado y gris, el servidor no tiene configurado el push o el navegador lo bloqueó (se permite en el candado junto a la dirección) |
| Ver todas | En la campanita, **Ver todas**: la lista completa con el filtro **Sin leer**, páginas y **Marcar todas como leídas** |
| Ver la campanita | El ícono de campana arriba a la derecha muestra un punto rojo si hay sin leer (se revisa cada minuto); al abrirla se ven las últimas 15. Pulsar una la marca como leída y abre lo que avisa (la venta, el crédito, la solicitud, el producto…) (`GET /api/v1/notificaciones`, `/no-leidas`) |
| Marcar como leída | Al pulsarla, o **Marcar todas como leídas** (`POST /{id}/leida`, `POST /leidas`) |
| Recibir push en el celular o el navegador | Al iniciar sesión la aplicación registra el dispositivo; al cerrar sesión lo da de baja |
| Elegir qué recibir | En **Mi cuenta → Notificaciones**: push y WhatsApp por evento, y **No molestar en un horario** (por ejemplo, de 10 p. m. a 6 a. m.): lo que llegue en ese horario se envía al terminar (`PUT /api/v1/notificaciones/preferencias`) |

Quien hace un cambio no recibe aviso de su propio cambio.

Avisos que existen:

| Aviso | A quién |
|---|---|
| Venta realizada · venta anulada · crédito nuevo · crédito por aprobar | Dueño |
| Cierre de caja con diferencia · stock bajo · productos pendientes de una importación | Dueño |
| Pago próximo · pago vencido · día sin ganancia · resumen periódico | Dueño (también por WhatsApp si se configuró) |
| Cambio en un producto · cambio en el calendario de pagos | Vendedores |
| Solicitud de crédito aprobada o rechazada | El vendedor que la pidió |
| Crédito vencido | El responsable del crédito |
| Tope de WhatsApp (80 % y 100 %) | Dueño y Super Admin |
