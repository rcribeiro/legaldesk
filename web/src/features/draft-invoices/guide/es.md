# Borradores de factura

Un **borrador de factura** es el documento que el cliente aprueba antes de que el estudio lo facture. Cada borrador viene de una [prefactura](/prebills) revisada y enviada a borrador: facturación emite los borradores y LegalDesk crea **un borrador por pagador** de la prefactura, todos a la vez. Están en **Facturación › Borradores de factura**.

## Lista de borradores

Las pestañas separan los borradores por estado, cada una con su cantidad: **Pendientes de aprobación**, **Aprobados**, **Facturados**, **Anulados** y **Todos**. Filtra por cliente, por fecha de emisión (desde, hasta) o por número (en el cliente, escribe parte del nombre o del código y elige en la lista; el ⓘ junto a **Número** explica qué escribir); los filtros aparecen como etiquetas y quedan en la dirección de la página. **Exportar** descarga todos los borradores de la pestaña abierta con los mismos filtros.

Los importes solo aparecen si tu perfil puede ver importes de facturación. Si no, las columnas de importe quedan ocultas.

## Página del borrador

La página muestra el borrador tal como se emitió:

- **Destinatario**: nombre, identificación fiscal, dirección, orden de compra, contactos de facturación y condición de pago del pagador **como estaban en la emisión**. Cambiar después el registro de la persona no altera un borrador ya emitido; anúlalo y emítelo de nuevo para usar los datos nuevos.
- **Importes**: honorarios brutos, descuentos e importe neto, en la moneda de la prefactura y, para un pagador facturado en otra moneda, también en esa moneda, con los tipos de cambio congelados en la prefactura.
- **Asuntos**: la parte de cada asunto en los importes de este pagador y los descuentos aplicados.
- **Historial**: quién emitió, aprobó, deshizo una aprobación o anuló, cuándo y por qué.

## Números y fechas

- **Número**: los borradores tienen su propia numeración, separada de las facturas, con **una secuencia continua por oficina de facturación** (Administración › [Series de facturas](/invoice-series)). Los borradores de una prefactura reciben números seguidos; un pagador con [oficina de facturación propia](/billing-arrangements) toma su número de la secuencia de esa oficina. Un número nunca se reutiliza: el borrador anulado conserva su número, y un borrador de importe cero se numera y emite como los demás.
- **Emisión**: siempre el día de la emisión, en la zona horaria del estudio. Una emisión que empieza antes de la medianoche y recibe su número después se fecha el nuevo día, con el vencimiento calculado de nuevo a partir de él, y ningún borrador recibe fecha anterior a la del último borrador numerado en la misma serie: así un número mayor nunca tiene fecha anterior a la de un número menor.
- **Vencimiento**: según la condición de pago del propio pagador; si no tiene, la del acuerdo de facturación; si ninguna, los días por defecto (los del cliente, para moneda local o extranjera, si no los del estudio en Configuración). Los días por defecto siempre terminan en un día hábil. Para condiciones por día del mes o día de la semana, la configuración **Pasar el vencimiento que cae en fin de semana o feriado al siguiente día hábil** decide si esa fecha se mueve. Los días hábiles son los **del calendario de la oficina de facturación** (la propia del pagador, cuando la tiene), con sus feriados. Facturación puede cambiar el vencimiento de cada borrador al emitir, nunca a un día anterior a la emisión.

## Aprobar un borrador

Cuando el cliente apruebe, abre el borrador y elige **Registrar aprobación**. Puedes anotar quién aprobó en el cliente y cómo (por ejemplo, el correo). El borrador pasa a **Aprobado**. Si se registró por error, **Deshacer aprobación** lo devuelve a **Pendiente de aprobación**, con un motivo que queda en el historial.

Un borrador nunca se aprueba solo: espera a que alguien registre la aprobación del cliente.

## Anular borradores y ajustar

Si el cliente pide cambios, abre la prefactura y elige **Anular borradores y ajustar**. **Todos** los borradores de esa prefactura quedan anulados (sus números se conservan) y la prefactura pasa a **En ajuste** con tu instrucción. Luego, **Volver a revisión** la reabre para ajustarla, enviarla de nuevo y emitir nuevos borradores con nuevos números.

## Quién puede

| Acción                              | Permiso                                                      |
| ----------------------------------- | ------------------------------------------------------------ |
| Ver todos los borradores            | Ver facturas y borradores, o cualquier permiso de borradores |
| Enviar una prefactura a borrador    | Enviar prefacturas                                           |
| Emitir borradores                   | Emitir borradores                                            |
| Registrar o deshacer una aprobación | Registrar aprobaciones de borradores                         |
| Anular borradores y ajustar         | Anular borradores                                            |

Sin estos permisos, ves los borradores de las prefacturas que revisas, o de las que eres el abogado responsable de la facturación.
