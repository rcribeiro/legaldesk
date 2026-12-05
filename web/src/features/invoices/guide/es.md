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

## Quién puede

| Acción                           | Permiso                                                                                                                 |
| -------------------------------- | ----------------------------------------------------------------------------------------------------------------------- |
| Ver todas las facturas           | Ver facturas y borradores, Emitir facturas, Emitir borradores, Registrar aprobaciones de borradores o Anular borradores |
| Enviar una prefactura a facturar | Enviar prefacturas                                                                                                      |
| Emitir facturas                  | Emitir facturas                                                                                                         |
| Ver importes y totales           | Ver importes de facturación                                                                                             |

Sin esos permisos, ves las facturas de las que eres el responsable de la facturación y, mientras tu perfil activo revisa prefacturas (Revisar mis asuntos en prefacturas o Revisar cualquier prefactura), las facturas de las prefacturas que revisas. Las abres desde la página de la prefactura; **Facturación › Facturas** aparece en el menú solo con uno de los permisos anteriores.
