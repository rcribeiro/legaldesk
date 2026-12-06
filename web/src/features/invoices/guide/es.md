# Facturas

La **factura** es el documento de cobro del estudio. Cada factura viene de una [prefactura](/prebills) revisada y enviada a facturar: quien factura emite las facturas y LegalDesk crea **una factura por pagador** de la prefactura, todas de una vez, y la prefactura pasa a **Facturada**. Están en **Facturación › Facturas**.

## Lista de facturas

Las pestañas separan las facturas por estado, cada una con su cantidad: **Emitidas**, **Anuladas** y **Todas**. Encima de la lista, los **totales de la pestaña** suman las facturas de la pestaña y de los filtros elegidos, un total por moneda: el importe neto y, debajo, los honorarios brutos y los descuentos. Cuando los filtros encuentran más de 50.000 facturas, **Todas** muestra "50.000+", las otras pestañas quedan sin cantidad y la pantalla pide un filtro (por ejemplo, por fecha de emisión) antes de mostrar los totales.

En **Filtro avanzado**, filtra por número, tipo de serie, oficina de facturación, cliente, acuerdo de facturación, responsable de la facturación, emisión, vencimiento, moneda, importes, estado o número de la prefactura. Los filtros aparecen como etiquetas y quedan en la dirección de la página. Haz clic en **Número**, **Emisión** o **Vencimiento** para ordenar; la lista empieza por las facturas más recientes. **Exportar** descarga todas las facturas de la pestaña abierta, con los mismos filtros y el mismo orden.

El nombre del pagador no es un filtro: filtra por cliente. Los importes solo aparecen si tu perfil puede ver importes de facturación; si no, las columnas de importe, los filtros de importe y los totales quedan ocultos.

## Página de la factura

La página muestra la factura como se emitió:

- **Encabezado**: número (con el prefijo de la serie), serie y oficina de facturación, estado, cliente, acuerdo de facturación y un enlace a la prefactura.
- **Destinatario**: nombre, CPF/CNPJ, dirección, orden de compra, contactos de facturación y condición de pago del pagador **como estaban en la emisión**. Cambiar el registro después no modifica una factura emitida.
- **Importes**: emisión, vencimiento, honorarios brutos, descuentos e importe neto, en la moneda de la prefactura y, para un pagador facturado en otra moneda, también en esa moneda, con el tipo de cambio usado.
- **Asuntos**: el importe de este pagador en cada asunto y los descuentos aplicados. Los registros (horas y cuotas) están en la prefactura, por su importe total, antes de la división entre los pagadores.
- **Historial**: quién la emitió o anuló, y cuándo.

## Números y fechas

Cada oficina de facturación tiene **una numeración continua de facturas**, en Administración › [Series de facturas](/invoice-series): las facturas de una prefactura reciben números seguidos y un número nunca se reutiliza. La emisión es siempre el día en que se emitió la factura, y un número mayor nunca tiene fecha anterior a la de un número menor de la misma serie.

## Reemitir y anular

Una factura emitida nunca se borra ni se edita: se **anula**, conserva su número, sus importes y el motivo, y aparece en la pestaña **Anuladas**. La página de la factura tiene tres acciones, cada una con un diálogo de confirmación. Los botones quedan deshabilitados, con el motivo al lado, cuando tu perfil no lo permite, cuando la prefactura no está **Facturada** o mientras los registros de la prefactura todavía se actualizan por una acción anterior (unos minutos en una prefactura grande).

### Reemitir

Úsalo cuando solo deben cambiar los datos de cobro: la dirección, la orden de compra, los contactos, los textos de la factura o el vencimiento. La factura se anula y se emite una nueva **con los mismos importes**, el **próximo número de la misma serie** y **la fecha de hoy**. La nueva factura lleva la dirección, la orden de compra y los contactos de facturación actuales del pagador en la regla de facturación, y el nombre y el número fiscal actuales de la persona. Los textos que escribas salen en la nueva factura en lugar de los de la prefactura. Antes de confirmar, el diálogo muestra la nueva fecha de emisión, el vencimiento calculado y el actual, y el nombre y la identificación fiscal del pagador como estaban y como quedarán, cuando cambiaron (si la reemisión no es posible, por ejemplo porque el pagador salió de la regla de facturación, el diálogo dice por qué y el botón Reemitir queda desactivado); el nuevo es el que escribas o, si lo dejas vacío, se calcula de nuevo con la condición de pago actual de la regla de facturación, desde hoy. La prefactura sigue **Facturada** y sus registros no cambian. La página muestra **Reemplaza la factura** en la nueva y **Reemplazada por la factura** en la anterior.

¿Por qué un número nuevo? La numeración de facturas es continua y nunca retrocede: un número usado, aunque esté anulado, no se emite de nuevo.

Reemitir no sirve cuando el pagador salió de la regla de facturación o pasó a ser otra persona: otro deudor es otra factura. Usa **Anular y liberar registros** y genera una nueva prefactura (Anular y corregir mantiene los pagadores de la prefactura).

### Anular y corregir

Úsalo cuando deben cambiar los importes. **Todas las facturas emitidas de la prefactura** se anulan (el diálogo dice cuáles), y la prefactura vuelve a **En ajuste** con lo que hay que corregir y los mismos registros, que dejan de estar facturados. Una vez ajustada, revisada y facturada de nuevo, cada factura nueva recibe un número nuevo y **reemplaza** la factura anulada del mismo pagador. Las cuotas de honorario fijo y los períodos de mínimo vuelven a la prefactura, y lo que consumió de un tope vuelve a quedar reservado para ella.

### Anular y liberar registros

Úsalo cuando esta prefactura no debe cobrar. **Todas las facturas emitidas de la prefactura** se anulan, la prefactura también, y sus registros vuelven a no facturados, libres para la próxima prefactura. Las cuotas de honorario fijo vuelven a pendientes (con el importe que tenían antes de una corrección en esta prefactura), los períodos de mínimo se reabren y lo que la prefactura reservó de un tope, o dejó como saldo para la siguiente, se devuelve.

### Cuando se rechaza una anulación

- **Saldo usado por otras prefacturas**: la prefactura dejó saldo de un tope por factura para la siguiente, y prefacturas ya facturadas lo usaron, de modo que devolverlo dejaría el saldo negativo. Anúlalas primero; el mensaje dice cuáles. Una prefactura aún en revisión que usó el saldo no impide **Anular y corregir**, que mantiene el saldo; **Anular y liberar registros** se rechaza mientras ella tenga ese saldo, y el mensaje la indica.
- **Las facturas cambiaron**: alguien reemitió una factura de la prefactura después de que abriste la página. Recarga y revisa.
- **Registros todavía en actualización**: espera unos minutos e inténtalo de nuevo.

## Quién puede

| Acción                                        | Permiso                                                                                                                                                     |
| --------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Ver todas las facturas                        | Ver facturas y borradores, Emitir facturas, Emitir borradores, Registrar aprobaciones de borradores, Anular borradores, Reemitir facturas o Anular facturas |
| Enviar una prefactura a facturar              | Enviar prefacturas                                                                                                                                          |
| Emitir facturas                               | Emitir facturas                                                                                                                                             |
| Reemitir facturas                             | Reemitir facturas                                                                                                                                           |
| Anular y corregir, Anular y liberar registros | Anular facturas                                                                                                                                             |
| Ver importes y totales                        | Ver importes de facturación                                                                                                                                 |

Sin esos permisos, ves las facturas de las que eres el responsable de la facturación y, mientras tu perfil activo revisa prefacturas (Revisar mis asuntos en prefacturas o Revisar cualquier prefactura), las facturas de las prefacturas que revisas. Las abres desde la página de la prefactura; **Facturación › Facturas** aparece en el menú solo con uno de los permisos anteriores.
