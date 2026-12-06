# Acuerdos de facturación

Un **acuerdo de facturación** es el trato con el cliente sobre cómo se cobra parte de su trabajo: el **tipo de honorario**, la moneda, el idioma de la factura, **quién paga y en qué porcentaje**, y qué registros de qué asuntos factura, desde qué mes. Los acuerdos están en [Facturación › Acuerdos de facturación](/billing-arrangements).

## El acuerdo de cada asunto

Todo asunto nuevo recibe su propio acuerdo, con el número y el título del asunto como nombre (por ejemplo "0001 – Consultoria Fictícia"). Factura los **honorarios, servicios tarifados, gastos y honorarios de éxito** del asunto desde el mes de apertura, en reales y en portugués, con el tipo de honorario **Por hora**, y el propio cliente paga el 100 % en su dirección principal. Los asuntos que ya existían recibieron un acuerdo igual, con los pagadores que tenían.

La mayoría de los asuntos se queda solo con su acuerdo. Crea otros cuando el estudio factura de otra forma, por ejemplo:

- **varios asuntos en una sola factura mensual**: un acuerdo que factura los honorarios de los doce asuntos de un cliente;
- **gastos aparte**: un acuerdo "Gastos trimestrales" que factura los gastos de varios asuntos, en otra factura y en otro momento.

Los valores de un acuerdo nuevo se **copian** del cliente al crearlo. Cambiar el cliente después no cambia los acuerdos existentes.

## Encontrar un acuerdo

En **Facturación › Acuerdos de facturación**, busca por el nombre o el código del acuerdo, filtra por **Tipo de honorario** o elige un **Cliente** para ver solo sus acuerdos. Las pestañas **Listo para facturar**, **Incompleto**, **Inactivo** y **Todos** muestran cuántos acuerdos hay en cada situación. Un acuerdo **incompleto** todavía no genera prefactura: ábrelo para ver lo que falta (ver [Listo para facturar](#listo-para-facturar)). En **Filtro avanzado**, combina condiciones; haz clic en el título de una columna para ordenar; **Exportar** genera un archivo CSV de la lista, con los filtros y el orden actuales.

## La pantalla del acuerdo

La pantalla de un acuerdo muestra, de arriba abajo:

- arriba, la situación del acuerdo y, si falta algo, lo que necesita para quedar [listo para facturar](#listo-para-facturar); al lado, **Generar prefactura** ([solo de este acuerdo](#generar-la-prefactura-de-un-acuerdo)) y **Desactivar** o **Activar** ([Desactivar un acuerdo](#desactivar-un-acuerdo));
- **General**: el cliente, el nombre, el tipo de honorario, la [oficina de facturación](#oficina-de-facturacion), la [moneda](#moneda) y los textos del acuerdo;
- **Pagadores**: quién paga y en qué porcentaje, con el idioma y los contactos de cada uno ([Pagadores](#pagadores), [Contactos de facturación](#contactos-de-facturacion));
- según el tipo de honorario, el [honorario fijo y las cuotas](#honorario-fijo-y-cuotas) o el [mínimo y los topes](#mixto-valor-minimo-y-topes);
- [Descuentos](#descuentos), la [Presentación en la factura](#presentacion-en-la-factura) y [Suspender facturación](#suspender-facturacion);
- **Guardar acuerdo** y, debajo, los [asuntos y registros cubiertos](#asuntos-y-registros-cubiertos), que se guardan aparte ([Dos botones de guardar](#dos-botones-de-guardar));
- el [Historial](#historial) de cambios.

En un acuerdo nuevo, la cobertura y el historial aparecen después de guardar el acuerdo por primera vez.

## Oficina de facturación

La **oficina de facturación** es la oficina que factura el acuerdo. Sus borradores y facturas se numeran en la **serie de esa oficina** (ver Series de facturas) y sus vencimientos saltan los **feriados de esa oficina**. Es obligatoria: un acuerdo sin oficina de facturación queda **incompleto** y no genera prefactura (pendiente de facturación "Acuerdo sin oficina de facturación").

- **Asunto nuevo:** el acuerdo propio del asunto recibe la oficina del asunto. Si el asunto se abrió sin oficina, elige la oficina de facturación en el acuerdo antes de facturar.
- **Acuerdo nuevo:** elige la oficina en la lista (solo oficinas activas). Una oficina desactivada después sigue en el acuerdo que ya la tiene.
- **Cambiar la oficina** vale para las próximas prefacturas. Cada prefactura guarda la oficina que el acuerdo tenía cuando se generó, y su borrador y su factura usan esa oficina, como en SISJURI: la oficina de una prefactura no cambia en la revisión.
- **Acuerdos traídos del sistema anterior:** la oficina viene de la **oficina a facturar** ("Escritório a faturar") del asunto que da las condiciones del acuerdo en SISJURI (el asunto principal del grupo), y no de la oficina del asunto, que puede ser otra. En las reglas del BackOffice de LegalDesk 12, viene de la oficina de la regla. Si el asunto no tenía oficina a facturar, o esa oficina no se trajo, el acuerdo queda sin oficina de facturación, con un pendiente de datos, hasta que alguien la elija.

### Oficina de facturación de un pagador

A un pagador lo puede facturar **otra oficina** que no sea la del acuerdo: abre **Contactos y valores propios** del pagador y elige su **Oficina de facturación**. El borrador y la factura de **ese pagador** se numeran en la serie de esa oficina (cada oficina mantiene su numeración, sin saltos) y sus vencimientos saltan los feriados de esa oficina; los demás pagadores siguen con la oficina del acuerdo. En una misma emisión, cada borrador toma el siguiente número de la serie de la oficina de su pagador. En blanco, vale la oficina del acuerdo.

Cada prefactura guarda, al generarse, la oficina de cada pagador. Cambiar después la oficina de un pagador vale solo para las próximas prefacturas: al cancelar los borradores para ajustar y emitirlos de nuevo, cada pagador sigue en la serie que guardó la prefactura.

En los acuerdos traídos de SISJURI, la oficina propia de un pagador del asunto principal (la oficina del pagador en el registro de varios pagadores del asunto) pasa a ser la oficina de facturación de ese pagador. Si esa oficina no se trajo, el pagador queda con la oficina del acuerdo, los asuntos del grupo reciben un pendiente de datos y el cambio de sistema espera hasta que la oficina se traiga y la precarga se ejecute de nuevo. El cambio de sistema también espera cuando un asunto hijo de un grupo tenía en SISJURI un pagador propio facturado por otra oficina: aquí el asunto hijo se factura con los pagadores del acuerdo del asunto principal, y el asunto hijo recibe un pendiente de datos para que el equipo de migración decida.

## Moneda

La **moneda** del acuerdo, la moneda propia de un pagador, la del honorario fijo y la de los topes se eligen de una lista: escribe el código (USD, BRL) o parte del nombre (dólar) y elige. La lista tiene las **monedas activas del estudio**, por código ISO 4217, con el nombre en el idioma del sistema ("BRL — real brasileño"). Una moneda que no está en la lista no se puede elegir; quien administra **Tipos de cambio e índices** activa otras en la pestaña Monedas (el enlace aparece al final de la lista para quien tiene ese acceso).

Un acuerdo que ya está en una moneda desactivada después se sigue guardando con ella; solo no se puede volver a elegir. En los acuerdos traídos del sistema anterior, la moneda llega por las monedas migradas (la "R" de SISJURI pasa a BRL). Una moneda antigua sin código ISO nunca se cambia por otra: la carga guarda la moneda predeterminada del estudio solo para no perder el acuerdo, el acuerdo recibe un pendiente de registro con el código antiguo, y la puesta en marcha espera. Mientras tanto el acuerdo **no se factura** (pendiente de facturación "Moneda migrada sin código ISO por confirmar"). Para liberarlo, elige la moneda correcta o, si la mostrada es correcta, marca **Confirmar moneda** y guarda; guardar otra cosa no confirma la moneda. La moneda de los topes se confirma aparte, de la misma forma (**Confirmar moneda de los topes**): cambiar una de las monedas no confirma la otra. También lo resuelve informar el código ISO de esa moneda en Tipos de cambio e índices y volver a ejecutar la carga.

**Fecha del tipo de cambio.** Cuando algo de la prefactura está en otra moneda, la prefactura siempre convierte al tipo del día anterior a su generación y muestra el tipo usado. La **Fecha del tipo de cambio** queda registrada en el acuerdo: la **fecha de emisión de la factura** (por defecto) o la **fecha de la prefactura**. Por ahora no cambia ningún importe.

## Pagadores

Los **pagadores** son de cada acuerdo: quién paga sus facturas y en qué porcentaje. Cada pagador es una persona con CPF o CNPJ (o extranjera), aparece una vez y tiene una **dirección de facturación**, que debe ser suya: **la factura y la NFS-e van a esa dirección**. Sin dirección elegida, vale la dirección principal.

Si la persona del pagador no tiene ninguna dirección, el pagador queda sin **dirección de facturación**. El acuerdo sigue **Listo para facturar** y las prefacturas por hora se generan, pero la pantalla muestra "Revisa antes de facturar": agrega una dirección a la persona y elígela en el pagador antes de emitir la factura, que se envía a esa dirección.

Los porcentajes tienen hasta dos decimales y deben sumar **exactamente 100 %**; el sistema lo verifica al guardar. Por ejemplo, 60 % y 40 % se aceptan; 60 % y 30 %, no. Cada pagador puede tener el **número de orden de compra** del cliente, impreso en sus facturas.

Cuando se unifican dos personas, los pagadores pasan al registro conservado; si ambas pagaban el mismo acuerdo, los porcentajes se suman.

## Contactos de facturación

Cada pagador tiene uno o más **contactos de facturación**: quién recibe su factura. El pagador es quien debe; el contacto es quien recibe. Muchas veces son la misma persona, pero no siempre: la empresa paga y sus facturas van a María, en su estudio contable.

- Un contacto es una persona (no necesita CPF), a la que se llega por el **correo electrónico**, el **teléfono** y, si hace falta, la **dirección de envío** elegidos para ella. En blanco, valen el correo y el teléfono principales de la persona.
- **Exactamente un contacto es el principal**: es el destinatario de la factura; los demás reciben copia.
- **La factura y la NFS-e van a la dirección de facturación del pagador.** Elige una dirección de envío solo cuando la factura se manda a otro lugar.
- Un pagador nuevo empieza con él mismo como contacto principal, en su correo principal.
- Si se quita de la persona un correo, teléfono o dirección elegido, la pantalla lo avisa y usa el principal hasta que elijas otro.
- Cuando se unifican dos personas, los contactos pasan a la persona que se mantiene, con el correo elegido.

Abre **Contactos y valores propios** en la fila del pagador para editarlos. Para alguien que aún no está registrado, usa **Nuevo contacto**: basta el nombre y el correo, sin CPF. Si ya existe una persona con el mismo nombre y correo, se usa esa.

Un **pagador** es el tomador de la NFS-e y necesita CPF o CNPJ. Una persona sin CPF/CNPJ puede elegirse como pagador; el acuerdo se guarda con un aviso para completar su registro antes de facturar.

## Valores propios de un pagador

Cada pagador recibe su propia factura, por su parte. Algunos valores pueden ser distintos para él: **moneda**, **idioma de la factura**, **idioma de la carta** y **descuento (%)**. El descuento propio de un pagador reemplaza, en su parte, los descuentos porcentuales del acuerdo: por ejemplo, con pagadores de 60 % y 40 %, descuento estándar de 10 % y descuento propio de 20 % para el segundo, honorarios de R$ 1.000,00 tienen un descuento de R$ 60,00 en la parte del primero y de R$ 80,00 en la del segundo. En blanco, vale el valor del acuerdo.

Junto a cada uno, la pantalla muestra el **valor efectivo** y de dónde viene: "del acuerdo" o "de este pagador". Por ejemplo, en un acuerdo en reales, el pagador "Fictícia Holding Inc." con moneda USD factura su parte en dólares ("USD (de este pagador)") y sigue en portugués ("Portugués (del acuerdo)"). Borrar su moneda vuelve a "BRL (del acuerdo)". Cuando algún pagador tiene valores propios, la sección de pagadores avisa cuántos.

## Condiciones de pago

Las **condiciones de pago** dicen cómo se calcula la fecha de vencimiento de cada factura a partir de su fecha de emisión:

1. **Días después de la emisión**, corridos o solo **días hábiles** de la oficina (sin sábados, domingos ni feriados de la oficina).
2. Después, la factura vence:
   - **el siguiente día hábil** de la fecha calculada; o
   - **en días del mes** (por ejemplo 15 y 30): el primero de esos días desde la fecha calculada; si no queda ninguno en el mes, el menor día del mes siguiente. Un día que el mes no tiene pasa a ser su último día (el 30 en febrero pasa a ser 28 o 29). Marca **usar el siguiente día hábil del mes** para que un día que cae en fin de semana o feriado pase al siguiente día hábil, o al anterior si el siguiente ya es del mes siguiente; o
   - **en días de la semana** (por ejemplo, viernes): el primero de esos días desde la fecha calculada; con **solo en la última semana del mes**, el último de esos días del mes; si ya quedó antes de la fecha calculada, el último del mes siguiente (nunca antes de la fecha calculada).

Un vencimiento hallado por un día del mes o de la semana que cae en sábado, domingo o feriado de la oficina de facturación pasa al **siguiente día hábil**, salvo que el estudio haya desmarcado esa opción en Configuración › Facturas.

Ejemplo: 10 días después de la emisión, luego día 15 o 30. Una factura emitida el 05/01 tiene como referencia el 15/01 y vence el 15/01; una emitida el 21/01 tiene como referencia el 31/01, que ya pasó el día 30, y vence el 15/02. El editor muestra cuándo vencería una factura emitida hoy, con los feriados de la oficina del asunto que el acuerdo factura (el asunto con el que se presenta; si no, el primero agregado); en las condiciones predeterminadas del cliente y en un acuerdo nuevo, con los feriados de todo el estudio y los nacionales.

El acuerdo recibe las condiciones del **cliente** al crearse (en la ficha del cliente, **Condiciones de pago**); después, cambiar las del cliente no cambia el acuerdo. Cada **pagador** puede tener las suyas, en **Valores propios**: sin ellas, valen las del acuerdo. Sin condiciones en el acuerdo ni en el pagador, la factura vence esa cantidad de días corridos después de la emisión, el siguiente día hábil: los **días del cliente** (en la ficha del cliente, **Días para vencer sin condiciones**) o, sin ellos, el **vencimiento estándar del estudio** (Configuración › Facturas). La moneda de la factura elige: en reales, los días en reales; en otra moneda, los días en moneda extranjera.

En la migración desde SISJURI, un acuerdo que factura varios asuntos de un grupo quedó con las condiciones del **asunto principal** del grupo (sin condiciones propias, las del cliente).

## Honorario fijo y cuotas

En un acuerdo cuyo tipo de honorario es **fijo en cuotas**, completa las **condiciones del fijo**: la moneda, el **monto base** de cada cuota, la **periodicidad** (cada cuántos meses), la **referencia inicial y final** y el **primer vencimiento**. Sin ellas, el acuerdo queda incompleto.

**Generar cuotas** muestra antes las cuotas que creará (número, período de referencia, vencimiento y monto) y las crea solo cuando confirmas. Salen de estas condiciones: la primera vence en el primer vencimiento y las siguientes cada tantos meses, mientras el vencimiento no pase de la referencia final. Cada cuota tiene su **período de referencia**: desde el primer día del mes del vencimiento anterior hasta el último día del mes anterior a su vencimiento (el de la primera cuota es siempre el mes anterior al primer vencimiento, cualquiera sea la periodicidad, como en SISJURI). Por ejemplo, mensual con primer vencimiento el 05/10/2026: la cuota que vence el 05/12/2026 es la de noviembre de 2026. La referencia final limita los vencimientos, no los períodos: con referencia de diciembre a febrero y primer vencimiento el 10/01, salen dos cuotas (de diciembre y de enero); para tener la de febrero, usa una referencia final en marzo. Las cuotas quedan en el asunto de menor número que factura el acuerdo.

- Solo puedes generar de nuevo después de eliminar las cuotas pendientes.
- Una cuota **pendiente** puede cambiarse (vencimiento, monto) o eliminarse.
- Con **Cuotas requieren aprobación**, cada cuota se aprueba en la lista de cuotas.
- Mientras haya cuotas pendientes, no se puede cambiar el tipo de honorario del acuerdo.
- Las cuotas fijas que se renuevan solas quedan registradas en el acuerdo; todavía no se renuevan solas.
- La cuota entra en la prefactura cuando su vencimiento está dentro de la **anticipación** de Configuración › Honorario fijo (en reales o en moneda extranjera). Un cliente puede tener anticipación propia, en la ficha del cliente; en blanco rige la del estudio.

### Actualización del importe

Con **Actualización** por índice o por tipo de cambio, la prefactura actualiza sola los importes fijos: cada cuota, el valor mínimo y la franquicia en valor del mixto. Nadie digita el importe actualizado, y las condiciones del acuerdo nunca cambian.

- **Por índice**: elige el **índice de reajuste** (IPCA, IGP-M o uno del estudio, con sus valores mes a mes en Tipos de cambio e índices), la **fecha base** y la **periodicidad de la actualización**. El importe cambia solo en los meses de aniversario: la fecha base más la periodicidad (anual: 12 meses). Cada mes multiplica por el índice del mes anterior (1 + índice ÷ 100), y el resultado se redondea al centavo una vez. Un índice negativo reduce el importe. Ejemplo: R$ 10.000,00 con fecha base en enero de 2026 e IPCA de 0,40% al mes, actualización anual: la cuota de diciembre de 2026 sale R$ 10.000,00; la de enero de 2027, R$ 10.490,70.
- **Por tipo de cambio**: elige las dos monedas; el importe se multiplica por la cotización del fin del período de referencia y se divide por la de la fecha base (cada una la del día anterior). Un período que termina después del día en que se genera la prefactura todavía no se actualiza.
- **¿Qué mes vale?** Una cuota se actualiza hasta el último mes de su período de referencia; el valor mínimo y la franquicia, hasta el último mes del período facturado.
- **Falta el índice de un mes**: el acuerdo queda con la pendiente **Índice de reajuste sin valor**, con el índice y los meses. El índice de un mes sale el mes siguiente; cuando se ingrese (o importe), vuelve a generar la prefactura. LegalDesk nunca cuenta un mes sin valor como 0%.
- **Actualización en menos de 12 meses**: el acuerdo avisa y se puede guardar. La Ley brasileña 10.192/2001, art. 2, § 1, declara nula la actualización monetaria con periodicidad inferior a un año en contratos en Brasil; revisa el contrato.
- La prefactura muestra en cada línea actualizada el importe base, el factor y los meses usados, y la cuota queda con el importe que la prefactura facturó. Cancelar la prefactura devuelve la cuota sin ese importe.
- Sin actualización, vale el importe actualizado de la cuota cuando lo tiene (por ejemplo, uno traído del sistema anterior); si no, el importe base.

### Cuotas traídas de SISJURI

Las cuotas de SISJURI vinieron al acuerdo que facturaba los honorarios del asunto en el mes de referencia de la cuota, con el mismo monto, vencimiento y período. Las **pendientes** siguen pendientes; las **facturadas** vinieron facturadas, con el número de factura de cada pagador; las **dadas de baja** vinieron dadas de baja. Ninguna cuota se cobra dos veces: ante la duda viene como facturada, con una incidencia de registro para revisar. La numeración es del acuerdo (un acuerdo con varios asuntos numera las cuotas de todos por fecha de vencimiento). Las condiciones de éxito no son cuotas y quedan guardadas para el honorario de éxito.

## Mixto, valor mínimo y topes

En el **mixto**, además de las condiciones del fijo, completa el **excedente**: el **período de excedente** (cada cuántos meses se suman las horas, contando desde la referencia inicial del fijo) y la **franquicia**, lo que el fijo ya incluye, en monto o en horas. En cada período, las horas que superen la franquicia son el excedente.

En el **valor mínimo**, el mínimo es el **monto base** del fijo y el período es la **periodicidad** del fijo. En **Cálculo**, un acuerdo nuevo usa _el mayor entre las horas y el mínimo_. Los acuerdos traídos del sistema anterior pueden usar uno de los otros dos cálculos que tenía: _excedente más el mínimo con descuento_ (el descuento se aplica al mínimo aunque las horas lo superen) o _mínimo más las horas que superen las incluidas_. Si el sistema anterior no decía cuál era, el campo queda en blanco y el acuerdo queda incompleto hasta que alguien elija. Cuando más de tres períodos terminados todavía no se cobraron (una referencia inicial en el pasado), el acuerdo muestra cuántos son y solo los cobra después de que uses **Cobrar los períodos**; o cambia la referencia inicial.

En los tipos **con tope**, completa el **tope general** (para todo el acuerdo), el **tope por factura** (para cada prefactura) o ambos, en la **moneda de los topes** (en blanco, la moneda del acuerdo). El **saldo inicial consumido** es lo que ya se había consumido del tope general antes de este sistema. La pantalla muestra el **disponible del tope general**, lo **consumido en prefacturas** y el **saldo a facturar** del tope por factura; esos valores no se escriben. En un acuerdo traído de SISJURI, el disponible aparece como desconocido hasta que se migre lo consumido del tope en SISJURI.

Sin el permiso **Ver importes de facturación**, ves las condiciones sin sus montos (monto base del fijo, franquicia en monto, topes y saldos), no puedes filtrar ni ordenar la lista por ellos y exportas la lista sin esas columnas; al guardar, los montos del acuerdo quedan como estaban.

## Suspender facturación

En **Suspender facturación**, marca el tipo de registro cuya facturación está suspendida (honorarios, servicios tarifados, gastos o éxito) e indica el motivo. Un tipo suspendido no se factura: sus registros quedan pendientes de facturación hasta que lo desmarques, y con los honorarios suspendidos el acuerdo no genera prefactura (ni horas, ni cuotas, ni valor mínimo o excedente). El encabezado del acuerdo muestra qué está suspendido y por qué, y la lista de acuerdos filtra por **Suspender facturación**. En un estudio que usaba SISJURI, la suspensión de honorarios y de gastos del asunto se trajo al acuerdo (la de gastos también suspende los servicios tarifados, como hacía SISJURI). Un asunto hijo con la facturación suspendida solo en SISJURI se factura con su grupo, por el acuerdo del grupo, y queda con una incidencia de registro para que la revises.

## Descuentos

Cada acuerdo tiene su lista de **descuentos**, en el orden que quieras. Para cada uno:

- **Tipo:** un **porcentaje** (dos decimales; negativo es un recargo) o un **monto fijo** en la moneda del acuerdo.
- **Asuntos:** todos los asuntos cubiertos (por defecto) o algunos.
- **Base:** los honorarios antes de descuentos (por defecto) o el monto después de los descuentos de arriba en la lista.
- **Vigencia:** desde qué mes hasta qué mes; en blanco, siempre.

El **descuento estándar** es el primer descuento vigente en el mes cuando es un porcentaje sobre los honorarios de todos los asuntos; un descuento cuya vigencia terminó no cuenta. El **descuento del asunto**, indicado en la fila de honorarios del asunto en _Asuntos y registros cubiertos_, reemplaza el descuento estándar para ese asunto.

**¿Por qué mi prefactura muestra el mismo descuento dos veces?** Cuando una prefactura abarca más de un mes y los descuentos vigentes cambian entre esos meses (un descuento que empieza o termina a mitad del período, o un descuento del asunto que cambia de un mes a otro), cada mes recibe los descuentos vigentes en él: las horas de septiembre llevan el descuento de septiembre, y las de octubre, el de octubre. Una cuota de honorario fijo cuenta en su mes de referencia. Por eso el mismo descuento puede aparecer una vez por mes, cada línea con su mes y su base. Ejemplo: descuento del asunto de 10% hasta septiembre y de 5% desde octubre, con R$ 400,00 de horas en cada mes: R$ 40,00 en 09/2026 y R$ 20,00 en 10/2026. Un descuento de monto fijo se da una vez por prefactura y se reparte entre los meses en que está vigente, en proporción a los honorarios de cada mes; el descuento propio de un pagador también se calcula mes a mes sobre su parte, también en los meses en que el acuerdo no tiene descuento. Cuando los descuentos son los mismos en todos los meses, la prefactura muestra una línea por descuento, como si fuera un solo mes.

## Presentación en la factura

En **Presentación en la factura**, registra si el acuerdo debe tener **una sección por asunto** (por defecto) o mostrar los asuntos **como un solo asunto**, bajo el número y título de uno de sus asuntos o bajo un título escrito, y si debe aparecer el asunto de cada registro. Esto no cambia el asunto principal (padre) de ningún asunto.

## Asuntos y registros cubiertos

Cada fila de la **cobertura** dice qué tipo de registro de un asunto factura el acuerdo, **desde qué mes** y, si quieres, **hasta qué mes**. Los tipos de registro son **honorarios** (las horas y lo que el tipo de honorario calcula a partir de ellas, como un fijo, un tope o un mínimo), **servicios tarifados**, **gastos** y **honorarios de éxito**.

- **Un acuerdo por asunto, tipo y mes.** Dos acuerdos pueden facturar el mismo asunto (los honorarios en uno, los gastos en otro), pero nunca el mismo tipo de registro en el mismo mes. Si una fila se superpone con la de otro acuerdo, el sistema la rechaza y dice qué acuerdo y qué meses.
- **Cada registro va al acuerdo de su mes:** un registro de horas por el día trabajado, un gasto por su fecha.
- **Solo asuntos del mismo cliente** pueden estar en un acuerdo.
- **Sin cobertura, no se factura.** Un registro cuyo asunto, tipo y mes ningún acuerdo cubre se puede registrar, pero no llega a ninguna prefactura. El recuadro Facturación del asunto muestra "Sin cobertura".

## Dos botones de guardar

**Guardar acuerdo** guarda los datos del acuerdo y los pagadores. La cobertura se guarda aparte, con **Guardar cobertura** y el motivo del cambio, porque modifica lo que factura cada asunto. Mientras la cobertura tiene cambios sin guardar, un aviso debajo lo indica; si haces clic en **Guardar acuerdo** en ese momento, LegalDesk pregunta antes, porque esos cambios se descartarían.

## Cambiar el acuerdo de un tipo de registro

En la pantalla del asunto, en el recuadro **Facturación**, usa **Cambiar acuerdo…** en un tipo de registro, elige el nuevo acuerdo (del mismo cliente), el mes desde el que factura y el motivo. El acuerdo actual deja de facturar ese tipo el mes anterior; los registros de meses anteriores se quedan con él. Ambos acuerdos registran el cambio en su historial.

Por ejemplo, para facturar los gastos de los asuntos 0001 y 0002 en un acuerdo "Gastos trimestrales" desde enero de 2027: un gasto de 0001 del 20/12/2026 se queda con el acuerdo propio del asunto; uno del 05/01/2027 va a "Gastos trimestrales"; las horas de 0001 siguen en su acuerdo propio.

## Asuntos hijos

Un asunto hijo (con **asunto principal**) siempre se factura con los acuerdos del asunto principal: cada tipo de registro del hijo queda en el acuerdo que factura el mismo tipo en el principal. Por eso LegalDesk rechaza agregar un asunto hijo a un acuerdo que no factura al principal, o mover un tipo de registro del hijo a un acuerdo distinto del del principal; el mensaje indica el acuerdo correcto. En la tarjeta **Facturación** del asunto hijo, **Cambiar acuerdo…** queda deshabilitado.

## Listo para facturar

Un acuerdo está **listo para facturar** cuando cubre al menos un asunto en el mes actual, los porcentajes de los pagadores suman 100 %, tiene [oficina de facturación](#oficina-de-facturacion) y tiene todo lo que exige su tipo de honorario. Un acuerdo **incompleto** se puede guardar; la pantalla muestra qué falta, y no factura mientras esté así. El mixto necesita además el período de excedente y la franquicia; el valor mínimo, cómo se calcula el mínimo; los tipos con tope, el monto del tope.

En la lista, las pestañas **Listo para facturar**, **Incompleto** e **Inactivo** muestran cuántos acuerdos hay en cada situación.

Recorre la lista con **Anterior** y **Siguiente**, en el pie; la posición (por ejemplo "11–20 de 70") muestra dónde estás, y **Por página** define cuántas filas tiene cada página. No hay salto a un número de página: para llegar a un acuerdo, busca, filtra u ordena por la columna que conoces.

## Generar la prefactura de un acuerdo

En la pantalla del acuerdo, **Generar prefactura** genera la [prefactura](/prebills) solo de este acuerdo, para el período que elijas. Si el acuerdo ya está en un lote en curso, la pantalla lo avisa. Un acuerdo incompleto no genera prefactura: queda con un pendiente que indica lo que falta. Un acuerdo inactivo no genera prefactura: actívalo antes.

## Ningún registro queda sin acuerdo

El estudio nunca debe perder facturación porque un asunto quedó sin acuerdo. Por eso:

- **Al registrar horas** en un asunto, tipo y mes que ningún acuerdo cubre, el registro se guarda normalmente, pero la pantalla avisa que no se facturará hasta que un acuerdo lo cubra, y se abre al instante un **pendiente de facturación**. El recuadro **Facturación** del asunto lista esos meses.
- **Cada noche**, el sistema revisa todos los asuntos y abre un pendiente por cada asunto, tipo de registro y mes con registros sin facturar que ningún acuerdo cubre. Cuando un acuerdo los cubre, o se facturan, el pendiente se resuelve solo.
- Esos pendientes están en [Pendientes de facturación](/billing-issues), con el asunto, el mes y dónde corregirlos.
- Un asunto siempre mantiene al menos una fila de cobertura: se puede terminar, no borrar. Si un asunto queda sin acuerdo por una falla al crearlo, la revisión de la noche crea su acuerdo propio y abre un pendiente avisando.
- **Terminar o quitar cobertura** (guardar la cobertura o desactivar el acuerdo) se rechaza si dejaría sin acuerdo registros todavía no facturados; el mensaje dice qué asuntos y meses. Primero pasa esos registros a otro acuerdo con **Cambiar acuerdo…** en el asunto, que hace ambas cosas en una sola acción.

## Desactivar un acuerdo

Usa **Desactivar**, indica el **último mes** que factura el acuerdo y el motivo. La cobertura termina ese mes; los registros de meses siguientes necesitan otro acuerdo. **Activar** de nuevo no reabre la cobertura terminada.

## Revisores de la prefactura

En la prefactura, cada asunto lo revisa su propio flujo: el revisor del asunto, el socio responsable y los otros revisores, solo los que pueden revisar prefacturas. Cuando nadie del asunto puede (ni del asunto padre, para un asunto hijo), el asunto va a los **revisores de la prefactura** de este acuerdo, en el orden de la lista. **Reemplazan** el flujo del asunto; no son una revisión final después de él. Si nadie aquí puede revisar, el asunto va al socio responsable del cliente y, por último, al revisor predeterminado del estudio (Configuración › Revisión de prefacturas).

- Hasta 10 profesionales activos cuyo perfil tiene **Revisar mis asuntos en prefacturas** o **Revisar cualquier prefactura**; la búsqueda solo muestra esos.
- Cambia el orden con las flechas y haz clic en **Guardar revisores**. La lista se guarda aparte del resto del acuerdo, y el cambio queda en el historial.
- Quien pierda el permiso o deje el estudio sigue en la lista con el aviso **No puede revisar prefacturas** y se omite al generar: quítalo o cámbialo.
- Vale para las próximas prefacturas; las que ya están en revisión mantienen el flujo con que se generaron.
- En un acuerdo inactivo la lista solo se consulta, como la cobertura: reactiva el acuerdo para cambiarla.

## Historial

Todo cambio queda registrado en el acuerdo, con quién, cuándo, el motivo (cuando se pide) y los valores antes y después, un cambio por línea y en el idioma de la pantalla: datos del acuerdo ("Nombre: … → …"), pagadores con sus porcentajes y cobertura por código del asunto, con el descuento del asunto cuando lo hay ("Honorarios del asunto 63/2: sin cobertura → desde 11/2026"). Los cambios registrados antes de este formato se muestran como se grabaron.

## Quién modifica los acuerdos

Quien tiene el permiso **Registrar y modificar acuerdos de facturación** en su perfil activo: Administrador, Administrador de faturamento y Faturista, al comienzo. Solo quien tiene el permiso **Ver acuerdos de facturación** (perfiles listos: Administrador, Sócio revisor, Faturista, Administrador de faturamento y Administrador financiero) o puede modificar acuerdos o tipos de honorario ven los acuerdos, el menú **Acuerdos de facturación**, el recuadro **Facturación** de los asuntos y la exportación: cómo el estudio factura a un cliente (pagadores y porcentajes, tipo de honorario, observaciones) no aparece para abogados, pasantes ni secretarias. Quien registra asuntos también crea, sin ese permiso, el acuerdo propio de cada asunto nuevo. La búsqueda de pagadores muestra el CPF completo solo a quien puede exportar CPF completos; a los demás, enmascarado.

## Asuntos traídos del sistema anterior

Los pagadores de cada asunto migrado pasaron al acuerdo propio del asunto tal como estaban. Si el sistema anterior tenía a la misma persona dos veces como pagadora de un asunto, se mantuvieron las dos filas, con un **pendiente de registro** en el asunto que menciona ambas: revisa los porcentajes y deja solo una antes de guardar el acuerdo (el sistema no guarda a una persona dos veces).

## Tipos de honorario

En [Administración › Tipos de honorario](/billing-arrangements/fee-types), el estudio da nombre a los tipos de honorario que usa, por ejemplo "Por hora", "Mensualidad fija" o "Iguala mensual con excedente". Cada tipo tiene:

- un **código** corto y único (por ejemplo `HORA`), que no distingue mayúsculas de minúsculas;
- un **nombre** en portugués y, si quieres, en inglés y español, para quien usa LegalDesk en esos idiomas (sin ellos, aparece el nombre en portugués);
- un **método de cobro**, elegido de la lista de abajo.

Todo estudio empieza con un tipo por método (códigos `HORA`, `HORA-LG`, `HORA-LF`, `FIXO`, `MISTO`, `MINIMO` y `NCOBRAR`). Renómbralos, desactívalos o crea otros cuando quieras. No hay eliminación: un tipo **inactivo** ya no se puede elegir en nuevos acuerdos, pero los acuerdos que ya lo usan lo mantienen.

El acuerdo propio de cada asunto nuevo empieza con el tipo **Por hora** (`HORA`). Si lo desactivas, los nuevos acuerdos usan el primer tipo activo con el método Por hora; sin ninguno, el acuerdo queda incompleto hasta que alguien elija el tipo.

El **método de cobro** no cambia después de guardado, porque los acuerdos con ese tipo se cobran según él. Para usar otro método, crea otro tipo.

### Métodos de cobro

La plataforma define los métodos; el estudio no crea métodos nuevos, solo les da nombre.

| Método                        | Cómo cobra                                                                                                                                                    |
| ----------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Por hora                      | Las horas registradas, según el tarifario del asunto.                                                                                                         |
| Por hora con tope general     | Las horas, hasta un tope total para el acuerdo. Lo que pase del tope aparece en la prefactura como "Excedente del tope del contrato".                         |
| Por hora con tope por factura | Las horas, hasta un tope en cada prefactura. Lo que pase queda como saldo a facturar y se cobra en las prefacturas siguientes que queden por debajo del tope. |
| Honorario fijo en cuotas      | Un valor fijo, en cuotas, sin depender de las horas.                                                                                                          |
| Fijo más horas (mixto)        | Un valor fijo cada período y, con la frecuencia propia del excedente, las horas que pasen del valor incluido en el período.                                   |
| Valor mínimo                  | En cada período, el mayor entre el valor de las horas y un valor mínimo.                                                                                      |
| Sin cargo                     | No se cobra nada.                                                                                                                                             |

Por ejemplo, con un **valor mínimo** de R$ 10.000,00 por mes: si las horas de enero valen R$ 8.000,00, la factura es de R$ 10.000,00 (las horas más un complemento al valor mínimo de R$ 2.000,00); si las de febrero valen R$ 13.500,00, la factura es de R$ 13.500,00.

En el **mixto**, con R$ 10.000,00 por mes y excedente trimestral, si las horas del trimestre valen R$ 12.000,00 + R$ 7.000,00 + R$ 14.000,00 = R$ 33.000,00, el excedente que se cobra al final del trimestre es R$ 33.000,00 − R$ 30.000,00 = R$ 3.000,00: un mes por debajo del fijo compensa un mes por encima.

### Quién los registra

Quien tiene el permiso **Registrar tipos de honorario** en su perfil activo: Administrador y Administrador de faturamento, al comienzo. Ven la lista los mismos que ven los acuerdos.

### Ordenar y filtrar

Haz clic en el título de una columna para ordenar (Shift+clic suma columnas). En **Filtro avanzado**, combina condiciones, por ejemplo _Método de cobro es Valor mínimo_ o _Activo es igual a No_. El orden y los filtros quedan en la dirección de la página.
