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

### El PDF del borrador

Justo después de la emisión, la plataforma genera el PDF de cada borrador: la **carta de cobro** y el **informe de la factura** en un solo archivo, en el idioma del pagador. En el cuadro **Documentos** sigues su estado (**Generando**, **Listo** o **PDF no generado**) y usas **Descargar PDF**.

- Los importes del PDF son los de la emisión: cambiar el registro o la plantilla después no los cambia.
- **Generar el documento de nuevo** crea una nueva versión del PDF con la plantilla actual. Las versiones anteriores siguen disponibles en **Versiones anteriores**.
- Si el PDF no se genera, quien lo pidió recibe una notificación. Usa **Generar el documento de nuevo**.
- Descargar el PDF requiere ver importes de facturación, porque el PDF muestra importes.
- Una instalación sin el generador de informes produce un **documento de prueba**, marcado así en el cuadro, que no debe ir al cliente.
- El PDF de un borrador lleva la marca **BORRADOR** en todas las páginas.

## Números y fechas

- **Número**: los borradores tienen su propia numeración, separada de las facturas, con **una secuencia continua por oficina de facturación** (Administración › [Series de facturas](/invoice-series)). Los borradores de una prefactura reciben números seguidos; un pagador con [oficina de facturación propia](/billing-arrangements) toma su número de la secuencia de esa oficina. Un número nunca se reutiliza: el borrador anulado conserva su número, y un borrador de importe cero se numera y emite como los demás.
- **Emisión**: siempre el día de la emisión, en la zona horaria del estudio. Una emisión que empieza antes de la medianoche y recibe su número después se fecha el nuevo día, con el vencimiento calculado de nuevo a partir de él, y ningún borrador recibe fecha anterior a la del último borrador numerado en la misma serie: así un número mayor nunca tiene fecha anterior a la de un número menor.
- **Vencimiento**: según la condición de pago del propio pagador; si no tiene, la del acuerdo de facturación; si ninguna, los días por defecto (los del cliente, para moneda local o extranjera, si no los del estudio en Configuración). Los días por defecto siempre terminan en un día hábil. Para condiciones por día del mes o día de la semana, la configuración **Pasar el vencimiento que cae en fin de semana o feriado al siguiente día hábil** decide si esa fecha se mueve. Los días hábiles son los **del calendario de la oficina de facturación** (la propia del pagador, cuando la tiene), con sus feriados. Facturación puede cambiar el vencimiento de cada borrador al emitir, nunca a un día anterior a la emisión.

## Aprobar un borrador

Cuando el cliente apruebe, abre el borrador y elige **Registrar aprobación**. Puedes anotar quién aprobó en el cliente y cómo (por ejemplo, el correo). El borrador pasa a **Aprobado**. Si se registró por error, **Deshacer aprobación** lo devuelve a **Pendiente de aprobación**, con un motivo que queda en el historial.

Un borrador nunca se aprueba solo: espera a que alguien registre la aprobación del cliente.

## Emitir las facturas

Con los borradores aprobados, abre uno de ellos y elige **Emitir factura**. Los borradores de la misma prefactura se convierten en facturas **juntos**, una por borrador:

- cada factura lleva **los mismos importes** del borrador y los datos del pagador como estaban en él;
- el número viene de la serie de **facturas** de la oficina (distinta de la secuencia de los borradores), y la fecha es la del día de la emisión;
- el vencimiento se recalcula desde la nueva fecha, con la condición de pago vigente en la emisión (un cambio hecho después del borrador vale para la factura); los tipos de cambio son los del borrador;
- los borradores pasan a **Facturado**, y la página de cada uno muestra **Ver factura**.

En la lista de borradores, marca los borradores pendientes de aprobación o aprobados (hasta 500 a la vez) y elige **Emitir facturas**: cada prefactura marcada tiene sus borradores emitidos juntos, en segundo plano.

Si la firma exige la aprobación del borrador por el cliente (configuración **Exigir la aprobación del borrador por el cliente**), todos los borradores de la prefactura deben estar **Aprobados**; una aprobación deshecha antes de que termine la emisión hace que la emisión se rechace, sin usar número, y la prefactura vuelve a **Borrador emitido**. Sin esa exigencia, los borradores pendientes de aprobación también se convierten en facturas. Una prefactura tiene como máximo una factura emitida por pagador.

### Emitir de todos modos, sin la aprobación del cliente

Cuando el estudio exige la aprobación y algún borrador de la prefactura todavía espera al cliente, **Emitir factura** no está disponible. Quien tiene el permiso **Emitir facturas de borradores no aprobados** (por defecto, el perfil Administrador de faturamento y el Administrador, que tiene todos los permisos) ve en su lugar **Emitir de todos modos**:

- la confirmación lista, por número y pagador, todos los borradores de la prefactura que esperan aprobación; revísala antes de confirmar;
- las facturas salen con los mismos importes de los borradores, como en una emisión normal;
- queda registrado con tu nombre: el historial de la prefactura muestra **Facturas emitidas sin aprobación del cliente**, y el de cada uno de esos borradores, **Facturado sin aprobación del cliente**.

Si otro borrador pierde su aprobación después de que abriste la página, la emisión se rechaza sin usar número: revisa la lista actualizada y confirma de nuevo. La emisión también se rechaza, sin usar número, si se quita el permiso de tu perfil antes de que termine. **Emitir facturas** en la lista de borradores nunca emite sin aprobación; para eso, abre un borrador de la prefactura. Con más de 100 borradores esperando aprobación en la misma prefactura, registra las aprobaciones antes de emitir.

## Anular borradores y ajustar

Si el cliente pide cambios, abre la prefactura y elige **Anular borradores y ajustar**. **Todos** los borradores de esa prefactura quedan anulados (sus números se conservan) y la prefactura pasa a **En ajuste** con tu instrucción. Luego, **Volver a revisión** la reabre para ajustarla, enviarla de nuevo y emitir nuevos borradores con nuevos números.

## Quién puede

| Acción                                               | Permiso                                                      |
| ---------------------------------------------------- | ------------------------------------------------------------ |
| Ver todos los borradores                             | Ver facturas y borradores, o cualquier permiso de borradores |
| Enviar una prefactura a borrador                     | Enviar prefacturas                                           |
| Emitir borradores                                    | Emitir borradores                                            |
| Registrar o deshacer una aprobación                  | Registrar aprobaciones de borradores                         |
| Emitir las facturas de los borradores                | Emitir facturas                                              |
| Emitir de todos modos, sin la aprobación del cliente | Emitir facturas y Emitir facturas de borradores no aprobados |
| Anular borradores y ajustar                          | Anular borradores                                            |
| Descargar el PDF del borrador                        | Ver importes de facturación                                  |
| Generar el PDF del borrador de nuevo                 | Emitir borradores                                            |

Sin estos permisos, ves los borradores de las prefacturas que revisas, o de las que eres el abogado responsable de la facturación.
