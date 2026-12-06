# Prefacturas

Una **prefactura** reúne lo que un [acuerdo de facturación](/billing-arrangements) tiene para facturar en un período: las horas de los asuntos que cubre y las cuotas de honorario fijo que vencen. Está en **Facturación › Prefacturas** y empieza **En revisión**.

La prefactura guarda las **condiciones del acuerdo al momento de generarla**: pagadores y participaciones, contactos de cobro, descuentos, moneda e idioma. Si alguien cambia el acuerdo después, la prefactura ya generada no cambia; el cambio vale para la próxima generación. Así, el importe que recibe el cliente es siempre el que se revisó.

## La lista de prefacturas

En **Facturación › Prefacturas**, las pestañas separan las prefacturas, cada una con su cantidad:

- **Mis revisiones**: las prefacturas no canceladas en las que revisas o revisaste algún asunto, incluso después de concluirlo. Aparece para quien tiene el permiso **Revisar mis asuntos en prefacturas**. Quien no puede ver todas las prefacturas ve solo esta pestaña.
- **En revisión**: las que aún tienen asuntos en revisión (la lista abre en ella).
- **Revisadas**: las que tienen todos los asuntos concluidos, con o sin restricciones.
- **Enviadas**: las enviadas a borrador o a facturar, que esperan la emisión. En esta pestaña, **Emitir…** emite varias de una vez ([mira cómo](#emitir-varias-prefacturas-de-una-vez)).
- **Borrador emitido** y **Facturadas**: las que ya tienen borradores o [facturas](/invoices).
- **Canceladas** y **Todas**.

Filtra por cliente, por acuerdo o por **Período hasta**; [genera nuevas prefacturas](#generar-prefacturas) con **Generar prefacturas** y [exporta](#exportar) la lista con **Exportar** (en todas las pestañas menos **Mis revisiones**). Haz clic en el número de una prefactura para abrirla.

Para encontrar una prefactura por su número, escríbelo en **Número** (por ejemplo `98`) o un rango (`90-120`) y presiona Enter; el filtro aparece como etiqueta y queda en la dirección de la página, y la exportación usa el mismo filtro. Haz clic en el título **Número** de la tabla para ordenar por número (otra vez, de mayor a menor; una tercera vez vuelve a las más recientes primero).

En los filtros de cliente y de acuerdo, escribe parte del nombre o del código y elige en la lista; los filtros que tienen ayuda muestran un ⓘ junto al nombre. Si tu perfil no permite generar prefacturas, **Generar prefacturas** queda desactivado con el motivo al lado. Si no permite ver valores, un aviso arriba de la lista lo dice y las columnas de valores no aparecen.

## Generar prefacturas

Usa **Generar prefacturas** y elige:

- **Qué acuerdos**: los acuerdos elegidos, los acuerdos de los clientes elegidos o todos los acuerdos de la firma (hasta 500 acuerdos o clientes por vez).
- **Período de honorarios**: **Hasta** es obligatorio; **Desde** es opcional. En blanco, entra todo lo pendiente hasta la fecha final.
- **Tipos de registro**: esta versión genera prefacturas de **honorarios** (horas y cuotas de honorario fijo).

LegalDesk crea un **lote de prefacturas** y genera una prefactura por cada acuerdo con algo para facturar. La pantalla del lote se abre enseguida y muestra el avance. En la pantalla de un acuerdo de facturación, **Generar prefactura** hace lo mismo solo para ese acuerdo.

Un acuerdo que ya está en un lote en curso no entra en otro al mismo tiempo: el segundo lote lo muestra como **En otro lote**, con el enlace a él.

Para encontrar una prefactura en la lista, filtra por cliente, por acuerdo o por **Período hasta**: la fecha en que termina el período de honorarios de la prefactura.

## Seguir el lote

La pantalla del lote se actualiza sola cada 5 segundos mientras el lote está en curso. Muestra cuántos acuerdos terminaron con cada resultado; haz clic en un resultado para ver solo esos acuerdos:

- **Generada**: la prefactura está lista, con el enlace a ella.
- **Nada que facturar**: el acuerdo no tenía nada pendiente en el período.
- **Con pendientes**: algo impide la prefactura de ese acuerdo, como un profesional sin tarifa o una cuota sin aprobar. El acuerdo entero queda sin prefactura y los demás siguen normalmente. El enlace lleva a los [pendientes de facturación](/billing-issues) del acuerdo, cada uno con su causa y dónde corregirlo.
- **Falló**: un error técnico, después de tres intentos.
- **En otro lote**: otro lote ya estaba generando ese acuerdo.

Cuando el lote termina, **Reprocesar fallidos** crea un nuevo lote, con el mismo período, para los acuerdos que fallaron o quedaron con pendientes. Corrige los pendientes antes. **Cancelar lote** (solo quien lo inició) deja de generar los acuerdos que siguen en cola; los que ya se están generando terminan, para que nunca quede media prefactura.

Si algún cliente del lote tiene registros que ningún acuerdo cubre, el lote avisa cuántos pendientes de ese tipo hay: esos registros no entran en ninguna prefactura hasta que un acuerdo los cubra.

Si algún asunto de una prefactura quedó sin revisor (nadie de quienes lo revisarían, ni siquiera el revisor predeterminado del estudio, puede revisar prefacturas), el lote avisa cuántos, y la fila del acuerdo trae el enlace **asuntos sin revisor**, que abre la prefactura ya filtrada. La prefactura se genera igual: elige un revisor para esos asuntos o ajusta el [revisor predeterminado](/settings).

## Lotes de prefacturas

En **Facturación** › [Lotes de prefacturas](/prebill-batches) están los lotes que iniciaste, del más reciente al más antiguo, en las pestañas **En curso**, **Terminados**, **Cancelados** y **Todos**. Los lotes en curso muestran su avance; los terminados, cuántos acuerdos se generaron, quedaron con pendientes o fallaron. Quien puede ver los lotes de todos marca **Mostrar los lotes de todos**.

## Por qué un registro no está en la prefactura

Un registro de horas entra en la prefactura cuando es facturable, todavía no se facturó, es de un asunto y un mes que el acuerdo cubre y está dentro del período. Queda fuera cuando:

- **ningún acuerdo cubre** el asunto ese mes: revisa los pendientes de facturación;
- se marcó como **no facturable**;
- **ya está en otra prefactura en revisión**: un registro nunca está en dos prefacturas a la vez, y un lote nuevo no reemplaza una prefactura en revisión;
- la firma activó **Retener prefacturas hasta la revisión por asunto** y el registro todavía **espera la revisión por asunto**: el acuerdo queda con un pendiente y sin prefactura hasta la revisión;
- el acuerdo es de **honorario fijo**: las horas de sus asuntos entran solo cuando están en el período de referencia de una cuota facturada, como **Incluido en el honorario fijo**, con importe cero (si la firma usa esa opción en Configuración);
- el acuerdo es de **valor mínimo** y el registro es de un período que todavía no terminó (entra cuando el período termine) (un registro de un período ya facturado entra en la próxima prefactura, ver abajo).

### Valor mínimo

En un acuerdo de **valor mínimo**, la prefactura cobra cada período que terminó hasta la fecha final del lote y todavía no se facturó, del más antiguo al más nuevo, incluso un período sin horas. Las horas del período aparecen por su importe; una línea más en cada asunto con horas en el período (dividida por las horas de cada uno) lleva el total del período a lo que cobra: **Complemento al valor mínimo** cuando las horas quedan por debajo del mínimo, **Descuento sobre el valor mínimo** cuando el acuerdo descuenta el mínimo, o **Ajuste al valor mínimo** cuando parte de las horas ya está incluida en el mínimo. Los descuentos del acuerdo se aplican sobre ese total. El período se cobra entero, con todas sus horas, aunque el lote empiece después del primer día del período.

Un registro cargado después de que su período se facturó entra en la próxima prefactura: el período se recalcula con él y la prefactura cobra solo la diferencia con lo ya cobrado, nunca menos que cero, en una línea **Ajuste del valor mínimo por registros posteriores**. Si las horas siguen por debajo del mínimo ya cobrado, la diferencia es cero.

### Topes

En un acuerdo **por hora con tope**, la prefactura aplica los topes a los honorarios de las horas, antes de los descuentos (los descuentos se aplican sobre lo que se cobra):

- **Tope por factura**: cuando los honorarios pasan el tope, una línea **Excedente del tope por factura** quita lo que pasó, y ese monto queda como **saldo a facturar**. Una prefactura que queda por debajo del tope cobra de ese saldo con una línea **Saldo de facturas anteriores**, hasta llegar al tope. Un período sin horas también genera prefactura cuando hay saldo. Ejemplo: tope de 10.000,00; enero con 14.000,00 cobra 10.000,00 y guarda 4.000,00; febrero con 7.000,00 cobra 7.000,00 + 3.000,00 del saldo; marzo sin horas cobra el 1.000,00 que quedó.
- **Tope general del contrato**: lo que queda del tope (el tope menos lo consumido antes de LegalDesk y lo reservado por las prefacturas) es lo máximo que cobra la prefactura. Por encima, una línea **Excedente del tope del contrato** quita la diferencia. El monto cobrado queda **reservado** en el tope desde la generación, para que dos prefacturas abiertas nunca cobren el mismo saldo; anular la prefactura devuelve la reserva.
- Con los dos topes, se aplica primero el tope por factura y luego el tope general sobre el resultado.
- **Tope agotado**: sin nada restante, el acuerdo queda con la pendiente **Tope del contrato agotado** y las horas siguen por facturar, salvo que el estudio active **Emitir prefacturas con el tope agotado** en Configuración: entonces la prefactura sale en cero (el excedente quita todo) y las horas se facturan.
- Con varios asuntos, cada línea de tope se divide entre ellos por los honorarios de cada uno; con varios pagadores, por la parte de cada pagador.

Una cuota de honorario fijo entra cuando está pendiente, vence hasta la fecha final del período (más los días de anticipación configurados) y, si el acuerdo lo exige, está aprobada.

### Mixto

En un acuerdo **mixto**, la prefactura cobra las cuotas del fijo que vencen en el período, como en el honorario fijo, y cada período de excedente que terminó hasta la fecha final del lote y todavía no se cobró. Las horas del período aparecen por su importe y una línea **Franquicia del contrato** descuenta lo que el fijo ya incluye (la franquicia, en monto o en horas): lo que queda es el excedente. Si las horas no superan la franquicia, el período queda en cero y sus horas quedan cobradas por ella. Un registro cargado después de que su período se cobró entra en la próxima prefactura, solo por la diferencia que hace en el excedente.

## Descuentos y pagadores

Cada asunto de la prefactura muestra sus honorarios brutos, los **descuentos** en líneas separadas, con el origen de cada uno (**Del acuerdo**, **Del asunto** o **Del pagador**), y los honorarios netos.

- Un descuento porcentual se calcula una vez sobre los honorarios del asunto y se redondea al centavo. El descuento del asunto, cuando existe, reemplaza el descuento estándar del acuerdo para ese asunto.
- Un descuento de importe fijo se reparte entre los asuntos en proporción a los honorarios de cada uno.
- **¿Por qué mi prefactura muestra el mismo descuento dos veces?** Cuando la prefactura abarca más de un mes y los descuentos vigentes cambian entre esos meses (un descuento que empieza o termina a mitad del período, o un descuento del asunto que cambia), cada mes recibe los suyos: las horas de septiembre llevan el descuento de septiembre, y las de octubre, el de octubre; una cuota de honorario fijo cuenta en su mes de referencia. Cada línea muestra entonces el mes al que corresponde, por ejemplo "horas y cuotas de 09/2026", y la base de ese mes. Un descuento de monto fijo se da una vez por prefactura y se reparte entre los meses en que está vigente. El descuento propio de un pagador vale en todos los meses, también en aquellos en que el acuerdo no tiene descuento, con una línea por mes. Cuando los descuentos son los mismos en todos los meses, hay una sola línea por descuento.
- Los descuentos nunca superan el importe al que se aplican: si lo superaran, el acuerdo queda con el pendiente **Descuentos mayores que el importe**.

Cuando el acuerdo tiene más de un **pagador**, cada asunto tiene una parte para cada uno, según su participación. Un pagador con descuento propio lo tiene calculado sobre su parte, en lugar de los descuentos porcentuales del acuerdo.

- Arriba en la prefactura, **Principales pagadores** muestra los pagadores con los mayores importes netos.
- La pestaña **Pagadores** los lista a todos, con participación, descuento propio y totales. Haz clic en el nombre de una columna para ordenar (de nuevo la invierte, una tercera vez la quita; con **Shift** suma una segunda columna) y usa **Filtrar** para ver solo los pagadores que cumplen las condiciones: pagador, participación, descuento propio, oficina de facturación y, si ves importes, bruto, descuentos y neto. El orden y el filtro quedan en la dirección de la página. **Ver asuntos y condiciones** abre la moneda y el idioma de la factura del pagador (con la indicación **del acuerdo** o **propio de este pagador**), el contacto principal y su parte en cada asunto.
- En la página de un asunto, **Ver la parte de cada pagador** muestra cuánto corresponde a cada pagador en ese asunto.

La parte de cada pagador en cada asunto se calcula con la misma regla que generó la prefactura, cada vez que la abres, por eso siempre cuadra con los totales del asunto y del pagador.

**El centavo que sobra.** Al dividir un importe, cada parte se redondea al centavo y las partes siempre suman exactamente el total. El centavo que sobra (o falta) va a la parte mayor; en caso de empate, al primer pagador del acuerdo, o al asunto de menor número. Por ejemplo, R$ 100,01 dividido en partes iguales queda R$ 50,00 para el primer pagador y R$ 50,01 para el segundo, según el orden del acuerdo.

## Importe reajustado

En un acuerdo cuyo honorario fijo se **actualiza** (por índice o por tipo de cambio, en el acuerdo de facturación), la prefactura actualiza sola cada cuota, el valor mínimo y la franquicia en valor del mixto. La línea muestra **Reajuste IPCA: importe base × factor = importe reajustado**, en la moneda del honorario fijo; haz clic en ella para abrir el **Detalle del reajuste**, con los meses e índices usados.

- **¿Qué mes vale?** La cuota se actualiza hasta el último mes de su período de referencia; el valor mínimo y la franquicia, hasta el último mes del período facturado. El importe solo cambia en los meses de aniversario (la fecha base más la periodicidad).
- **En otra moneda**, el importe se actualiza en la moneda del honorario fijo y después se convierte al tipo de la prefactura.
- Cuando un valor mínimo o una franquicia se divide entre varios asuntos, el detalle aparece en la línea del primer asunto.
- **Sin el índice de un mes** necesario, el acuerdo queda con la pendiente **Índice de reajuste sin valor** y la prefactura no se genera hasta que se ingrese el índice.
- Cancelar la prefactura devuelve la cuota con el importe reajustado que tenía antes.

## Otra moneda y tipo de cambio

La prefactura siempre está en la moneda del acuerdo. Cuando algo en ella está en otra moneda, la convierte al tipo de cambio y muestra el panel **Tipo de cambio de la prefactura** con cada tipo usado, su día y su origen (PTAX de cierre, registrado por el estudio o migrado del sistema anterior).

- **¿Qué tipo se usa?** El del día anterior al día en que se generó la prefactura. Si ese día no tiene cotización (fin de semana, feriado), el del último día hábil con cotización, dentro de los días hábiles configurados (5, por defecto); el panel avisa "sin cotización el ...". Un tipo registrado por el estudio vale antes que la PTAX del mismo día, salvo que el estudio configure lo contrario.
- **Sin tipo** en ese plazo, el acuerdo queda con la pendiente **Falta el tipo de cambio**, con el par y el día; ingresa la cotización en [Administración › Tipos de cambio e índices](/indicators) y vuelve a generar la prefactura.
- **Horas** valoradas por una tabla en otra moneda: cada línea muestra el importe en la moneda de la tabla y "× tipo = importe convertido". El redondeo es uno solo por grupo (asunto, profesional, tarifa y tipo de cambio): los centavos del asunto pueden diferir de la suma de las líneas convertidas una a una.
- **Cuotas** de honorario fijo en otra moneda: cada cuota se convierte y se redondea al centavo.
- **Valor mínimo** y **franquicia en valor** del mixto en otra moneda: el importe se convierte una vez y se redondea antes de compararlo con las horas.
- **Topes** en otra moneda: el tope por factura, el saldo por facturar y lo que queda del tope del contrato se convierten a la moneda de la prefactura. Lo que la prefactura reserva o guarda vuelve en la moneda del tope; cuando la prefactura usa todo lo que queda, la reserva es exactamente lo que quedaba, sin un centavo de diferencia.
- **Un pagador** facturado en otra moneda: la pestaña **Pagadores** muestra, debajo del neto, el importe en su moneda.

El tipo queda guardado en la prefactura: revisar la prefactura no lo cambia.

## Asuntos, profesionales e historial

La prefactura abre en una sola pantalla de trabajo, que ocupa toda la ventana y no se desplaza: solo la lista de asuntos y la de registros se desplazan, y dónde estás y los botones de página quedan siempre abajo.

- **Arriba**, en una línea: el número y el estado de la prefactura, el cliente, el acuerdo y el período, y sus totales (honorarios, descuentos, neto, total, líneas, horas y cuántos asuntos ya se concluyeron). Junto a las pestañas están **Exportar** y el botón **⋯**, con **Cancelar prefactura** y el lote que la generó.
- **A la izquierda, los asuntos** de la prefactura, todos a la vez (en una prefactura con más de 400 asuntos, la lista trae 400 por vez y carga los siguientes cuando te desplazas hasta el final o haces clic en **Cargar más asuntos**; la búsqueda, las pestañas, el orden y el filtro abarcan todos los asuntos). Elige qué ver: **Míos** (los asuntos en que eres el revisor ahora), **Por revisar** (los aún no concluidos), **Concluidos** o **Todos**, cada uno con su cantidad. Busca por código, título o cliente. **Ordenar**: haz clic en una columna (código, situación, cliente, revisor, líneas, editadas o valor) para ordenar por ella; otro clic la invierte y un tercero vuelve al orden de la prefactura; con **Shift+clic** sumas otra columna (hasta tres), y la flecha y el número muestran el orden. **Filtrar** muestra solo los asuntos que cumplen las condiciones: cliente, socio responsable, revisor, situación de la revisión, con registros editados o un rango de valor; cada condición se vuelve un chip, y la ✕ del chip la quita. El orden y el filtro quedan en la dirección de la página (un enlace muestra la misma lista), solo cambian la lista en pantalla, nunca el orden de la factura, y **Todos los asuntos › Registros** pasa a reunir solo los registros de los asuntos filtrados. La vista **Todos los asuntos › Asuntos** todavía no sigue este filtro: tiene sus propios filtros de situación y revisor, y sus acciones en lote se aplican a los asuntos que muestra. En una prefactura con más de 400 asuntos, el orden por cliente (por su código) y por revisor (por su nombre), el filtro por cliente y por socio responsable y la búsqueda abarcan todos los asuntos; las opciones de cliente y de socio del filtro son las de los asuntos ya cargados. Un nombre cambiado en su registro (del cliente, del asunto o del profesional) llega a ese orden en pocos segundos. En una prefactura generada antes de esta mejora, el orden por nombre queda desactivado con más de 400 asuntos y dice por qué; **Cancelar y generar de nuevo** lo activa. Cada asunto muestra su estado (un punto de color), quién es el revisor (**tú**, cuando eres tú), sus líneas, horas y valor. **Tus revisiones en esta prefactura** muestra cuántos de tus asuntos ya concluiste o pasaste a otro. El botón junto a las pestañas, o la tecla **[** (con el cursor en la lista o en los registros), oculta y muestra la lista; en el celular se abre con el botón **Asuntos**. Los **atajos de una tecla**, como **[** y las teclas de los registros, se pueden desactivar en **Ayuda** (útil si usas lector de pantalla o comandos de voz); los botones siguen haciendo lo mismo.
- **En el centro**, el asunto elegido (ver abajo) o **Todos los asuntos**, que tiene dos vistas. **Registros** muestra todos los registros de los asuntos de la lista de la izquierda en una sola lista, agrupados por asunto: cada asunto empieza con una fila de título con su código (haz clic para abrir el asunto), sus registros, el valor, el revisor y la situación, y la fila de totales suma los asuntos de la lista. Cambia el filtro de la izquierda (por ejemplo, **Míos**) para ver solo los registros de esos asuntos. En una prefactura con más de 400 asuntos, la vista muestra los registros de los primeros 400 asuntos de la lista y lo avisa; elige una pestaña o busca el asunto para ver los demás. Para cambiar registros, abre el asunto. **Asuntos** muestra los principales pagadores, el tipo de cambio, quién generó la prefactura y la lista de asuntos con filtros, para marcar varios y concluirlos o delegarlos de una vez.

Las otras pestañas usan el mismo centro:

- **Profesionales**: el resumen por profesional de toda la prefactura (mira abajo).
- **Pagadores**: mira arriba.
- **Instrucciones**: las instrucciones a facturación y los textos de la factura (ver abajo).
- **Historial**: lo que pasó con la prefactura, del más reciente al más antiguo; **Cargar más** trae los anteriores. En **Ordenar**, elige fecha y hora, evento o quién lo hizo; **Filtrar** muestra solo algunos eventos (por ejemplo, solo **Asunto concluido**) o solo los de una persona.

La pantalla trae una página por vez de cada pestaña, para seguir rápida aun en una prefactura con cientos de asuntos y pagadores.

### Resumen por profesional

La pestaña **Profesionales** muestra, para cada profesional con horas facturables en la prefactura, una fila por **categoría** y por **tarifa**: un profesional con dos tarifas (por ejemplo, porque cambió de categoría en el período) aparece en dos filas. Las filas se ordenan por categoría y, dentro de ella, por el nombre del profesional.

- **Reg.**: cuántos registros facturables.
- **Trabajado** y **Total trabajado**: el tiempo que el profesional registró y ese tiempo a la misma tarifa.
- **Facturable** y **Total facturable**: el tiempo que cobra esta prefactura, después de la revisión, y el importe de los registros a la tarifa.
- **% del importe**: la parte del profesional en el total facturable.
- **Total**: la suma de todos los profesionales de la prefactura, no solo de la página en pantalla.

La categoría y la tarifa son las del registro en la prefactura (las de la generación, o las de su último cambio), no las de hoy. Los importes están en la moneda de la prefactura; una tarifa de una tabla en otra moneda aparece en la moneda de la tabla. Los registros no facturables quedan fuera del resumen, y las horas incluidas en un honorario fijo cuentan como horas con importe 0,00. Los descuentos no aparecen aquí: son del asunto y de la prefactura, y los ves en los totales del asunto.

**Por qué el total de esta pestaña puede no coincidir con los honorarios de la prefactura.** El resumen suma solo los registros de horas, a su tarifa. Quedan fuera las cuotas de honorario fijo, los ajustes de mínimo y de excedente, los ajustes de tope y los descuentos: son del asunto o de la prefactura y aparecen en los totales del asunto. Además, el resumen redondea una vez por fila (profesional, categoría y tarifa), y los honorarios redondean por asunto, mes y grupo de cobro. Con tipo de cambio, o cuando el estudio guarda los importes de los registros sin redondear, los dos pueden diferir en algunos centavos.

**Por qué el total trabajado puede diferir del facturable en un centavo, con las mismas horas.** Cuando el estudio redondea el importe de cada registro al centavo (lo habitual), el total facturable suma esos importes ya redondeados; el total trabajado multiplica las horas trabajadas sumadas por la tarifa y redondea una sola vez. Por ejemplo, tres registros de 10 minutos a $ 350,00 la hora valen $ 58,33 cada uno, $ 174,99 facturable; los mismos 30 minutos trabajados dan $ 175,00 trabajado.

Si tu perfil no permite ver importes, la pestaña muestra solo las horas y los registros, una fila por profesional y categoría, con la columna **% de las horas** en lugar de **% del importe**. **Exportar profesionales** descarga una planilla con las mismas filas, en el mismo orden, con los importes solo para quien puede verlos.

**Ordenar y filtrar.** Haz clic en el nombre de una columna para ordenar por ella (otra vez invierte, la tercera vuelve al orden por categoría; **Shift+clic** suma otra columna). **Filtrar** muestra solo las filas que cumplen las condiciones: profesional (que también es el **cobrar como**: cada fila es el profesional por el que se cobran las horas), categoría, tarifa, registros, horas trabajadas, horas facturables, total facturable o % del total. Con un filtro, la fila de total pasa a **Total del filtro** y suma solo las filas que quedan; su % es la parte de ellas en el total de la prefactura. El orden y el filtro valen para todas las filas, no solo para la página en pantalla, quedan en la dirección de la página y van a la planilla de **Exportar profesionales**.

## Revisar los asuntos

Cada asunto de la prefactura tiene su **revisor del asunto**. Al generar la prefactura, la plataforma copia el **flujo de revisión** del asunto: primero el revisor del asunto, luego el socio responsable y luego los otros revisores, en el orden en que están en el asunto (como en SISJURI y LegalDesk 12, el revisor del asunto va antes que el socio; el orden de los otros revisores se cambia en el propio asunto). **Solo entra quien puede revisar prefacturas**: profesionales activos con usuario cuyo perfil tiene **Revisar mis asuntos en prefacturas** (o **Revisar cualquier prefactura**). Quien no lo tiene queda fuera y el siguiente del flujo toma su lugar. Por defecto revisan el Sócio revisor, el Gerente jurídico y el Coordenador; el Advogado, el Paralegal, el Estagiário y el Secretariado no. Si en tu firma los abogados revisan, el administrador agrega el permiso al perfil Advogado. El primero del flujo es el revisor.

**Cuando nadie del asunto puede revisar.** Si ninguna persona del asunto puede revisar prefacturas, la plataforma prueba, en este orden, hasta encontrar a alguien que pueda: el **asunto padre** (para un asunto hijo), con el mismo orden; el **socio responsable del cliente**; y el **revisor predeterminado de prefacturas** del estudio (en **Administración › Configuración**). Una etiqueta junto al flujo dice de dónde vino el revisor, por ejemplo **por el socio del cliente**. El estudio debe definir el revisor predeterminado antes de generar su primera prefactura: sin él, o si ya no puede revisar (inactivo, sin usuario o sin el permiso), **Generar prefacturas** y **Cancelar y generar de nuevo** no comienzan y dicen por qué, antes de cancelar nada. Si aun así nadie puede revisar, el asunto aparece como **Sin revisor** y solo quien puede revisar cualquier prefactura actúa en él; el lote avisa cuántos asuntos quedaron así en cada prefactura, con un enlace a ellos.

Ves la prefactura aunque no tengas permiso para ver prefacturas cuando revisas uno de sus asuntos y tienes **Revisar mis asuntos en prefacturas**: la lista muestra la pestaña **Mis revisiones**, con las prefacturas en que revisas o revisaste algún asunto, incluso después de concluirlo. El menú **Prefacturas** aparece para quien tiene ese permiso, para que el revisor llegue allí. Al abrir una prefactura con un asunto tuyo por revisar, la pantalla abre directo en el primero, con la lista en **Míos**; en **Mis revisiones**, **Revisar mis N asuntos** muestra cuántos asuntos tuyos faltan y te lleva directo al primero; desaparece cuando ya no tienes nada que revisar en esa prefactura. El permiso cuenta en el momento en que actúas: si sale de tu perfil, sigues como revisor del asunto, pero ya no actúas en él (la barra dice por qué) y quien puede revisar cualquier prefactura lo concluye o lo delega. **Si tienes más de un perfil**, entras en los flujos cuando _cualquiera_ de ellos tiene el permiso, pero solo ves y actúas en las prefacturas con ese perfil activo: cambia de perfil en el menú del perfil, arriba a la derecha.

**La barra del asunto** queda fija sobre los registros, con todo lo que el revisor necesita: el estado del asunto, el **flujo de revisión** (quien ya revisó aparece tachado y el revisor actual va marcado con ▶), **Concluir** (o **Ctrl+Enter**), **Pasar a** el siguiente del flujo (o **Ctrl+Shift+Enter**; la pantalla pregunta antes, diciendo a quién va el asunto, porque después solo el siguiente revisor puede devolverlo), **Delegar…**, **Más** (concluir con restricciones, pedir segunda revisión, devolver al revisor anterior, devolver al revisor, asumir) y **Siguiente**, que abre el próximo asunto de la lista (o **Alt+↓**; **Alt+↑** vuelve al anterior). Cuando no puedes actuar en el asunto, una línea justo debajo de la barra dice por qué, por ejemplo cuando el revisor actual es otra persona: ves todo, pero solo cambias cuando sea tu turno. Cuando es tu turno, un aviso dice cuántos asuntos tuyos faltan en esta prefactura y cuál viene después. Un asunto devuelto muestra la instrucción de facturación justo debajo de la barra.

**Al concluir, el siguiente se abre solo**: después de Concluir, Pasar, Devolver al anterior o Delegar, la pantalla abre tu siguiente asunto por revisar y dice lo que hizo ("Concluir: asunto 0412/0001. Abriendo 0412/0002."), con **Deshacer** para reabrir el asunto que acabas de concluir. Cuando no queda ninguno, avisa que terminaste y ofrece la siguiente prefactura de **Mis revisiones** que aún tiene asuntos tuyos por revisar. Para seguir en el mismo asunto después de actuar, desmarca **Abrir el siguiente asunto al concluir** en **Más**; tu elección queda guardada.

Estados de un asunto:

- **Pendiente**: nadie lo cambió todavía.
- **En revisión**: alguien ya lo cambió, o fue reabierto.
- **Devuelta**: facturación lo devolvió al revisor con una instrucción, que aparece en el asunto hasta que se concluya otra vez.
- **Concluida**: el revisor terminó.
- **Concluida con restricciones**: el revisor terminó, pero dejó un aviso a facturación (por ejemplo, "esperar la aprobación del cliente para 2 horas").

**Concluir revisión** marca como revisados los registros del asunto que aún estaban pendientes de revisión, como lo hacía LegalDesk 12. Reabrir o devolver el asunto después no deshace esa marca: para eso, deshaz la revisión de cada registro. Concluir un asunto solo cambia ese asunto. Cuando se concluye el último asunto, la prefactura pasa a **Revisada**, o **Revisada con restricciones** si algún asunto se concluyó con restricciones. Si un asunto se reabre o se devuelve, vuelve a **En revisión**. Mientras se recalculan los importes que se reparten entre los asuntos, la conclusión del último asunto espera unos segundos.

El revisor también puede **Pasar al siguiente revisor** o **Devolver al revisor anterior** en el flujo, y **Delegar** el asunto a otro profesional que puede revisar prefacturas: la lista de **Delegar** muestra solo esos profesionales, y la plataforma rechaza a quien no puede. Si ese profesional ya está en el flujo, el asunto pasa a su etapa; si no, toma el lugar del revisor actual en el flujo. El revisor anterior sigue viendo la prefactura. **Pasar** y **Devolver al anterior** se rechazan cuando la persona de esa etapa ya no puede revisar; en ese caso, delega. **Asumir** te hace revisor del asunto. En la pestaña **Asuntos** puedes marcar varios asuntos y concluirlos o delegarlos de una vez; cada asunto se trata por separado y la pantalla dice cuántos salieron bien. Para concluir de una vez, los asuntos elegidos pueden tener hasta 30.000 registros; por encima, concluye menos asuntos a la vez.

**Segunda revisión.** Después de revisar un asunto, puedes pedir que otra persona también lo revise, por ejemplo un socio sénior: en **Más**, elige **Pedir segunda revisión**, el segundo revisor (solo aparecen los que pueden revisar prefacturas) y, si quieres, el motivo. El asunto sigue **En revisión** con él, justo después de ti en el flujo, y el historial registra el pedido. Funciona con el asunto abierto o ya concluido, mientras la prefactura está en revisión. **Pedir segunda revisión no concluye el asunto**: en un asunto abierto, tus registros aún no revisados se marcan como revisados solo cuando el segundo revisor lo concluya; un asunto que ya concluiste se reabre, y los registros que tu conclusión marcó como revisados siguen revisados. El segundo revisor concluye el asunto, o te lo devuelve con **Devolver al revisor anterior**.

## Ver los registros

Debajo de la barra del asunto están sus registros, horas y cuotas; a la derecha, el **panel de detalles** (mira abajo) muestra el registro enfocado y el asunto. Cada registro cabe en una fila, con todos los campos a la vista: **#** (la posición del registro en el asunto), las marcas (● editado: distinto del original, ✓ marcado como revisado), **Fecha**, **Facturar como** (el profesional facturado; cuando trabajó otro profesional, aparece "por" y su sigla), **Cat.** (la categoría del profesional facturado en el mes del registro), **Tipo de actividad**, **Descripción**, los tiempos **Trab.** (trabajado), **Fact.** (facturable, lo que se cobra; con ▲ en rojo cuando supera el trabajado) y **Prod.** (productivo), **Tarifa** (el valor por hora), **Valor** y **Situación** (facturable o no facturable). Pasa el mouse sobre una celda para ver el texto completo o el nombre completo. Un registro **no facturable** aparece tachado, fuera de los totales; un registro editado tiene una barra amarilla a la izquierda (mira **Qué se editó**, más abajo).

En **Columnas** muestras más columnas: **Asunto**, **Profesional que trabajó**, **Categoría de factura**, **Aprobación**, **Revisión de facturación**, **Valor original** e **ID**. En la **densidad** (el botón de al lado) eliges filas **Compactas** (por defecto, con más registros en pantalla), **Normales** o **Cómodas** (la descripción en dos líneas). Las dos elecciones quedan guardadas para ti.

Solo la lista se desplaza: la barra del asunto, los nombres de las columnas y la **fila de totales** quedan siempre a la vista. La fila de totales muestra cuántos registros tiene el asunto y suma el tiempo facturable y el valor de los registros facturables (los no facturables quedan fuera). Un total grande ocupa las columnas vacías a su lado en la fila de totales, por eso nunca aparece cortado, ni en **Todos los asuntos** de una prefactura con un millón de registros. Al pie están la posición ("Registros 201–219 de 20.000"), la página de 100 registros ("Página 3 de 200") con los botones a la primera, anterior, siguiente y última, e **Ir a la línea**: escribe el número y pulsa Enter para ir directo a él. La pantalla busca los registros de 100 en 100 mientras te desplazas y guarda solo los que están cerca de lo que ves, por eso sigue rápida aun en un asunto con decenas de miles de registros.

### Filtrar los registros

Sobre los registros, la **Situación** muestra **Todos**, solo los **Facturables** o solo los **No facturables** con un clic. En **Filtrar** (o pulsa **F** en la lista) armas condiciones sobre **Fecha**, **Facturar como**, **Categoría**, **Tiempo facturable** y **Tiempo trabajado** (en horas, como en la lista), **Valor**, **Situación**, **Editado**, **Editado en el campo** (qué campo cambió la revisión), **Facturable por encima de lo trabajado** y **Con instrucción**, y sobre el registro de horas: **Profesional que trabajó**, **Tipo de actividad**, **Tiempo productivo**, **Marcado como revisado**, **Aprobación** (**Pendiente**, **Aprobado** o **Rechazado**), la **Oficina** y el **Grupo de práctica** de quien trabajó y, dentro de un asunto, **Descripción** (contiene, no contiene, vacía o con texto, sin distinguir mayúsculas ni acentos); en **Todos los asuntos** también **Asunto**. Elige si se cumplen **todas las condiciones** (Y) o basta **cualquiera** (O). Cada condición se vuelve un chip: su ✕ la quita, y **Borrar filtros** las quita todas.

Con un filtro, la fila de totales dice **Total del filtro** y, con el pie, cuenta solo los registros que lo cumplen: cuántos son, y el tiempo facturable y el valor de los facturables. El valor filtrado es la suma de esos registros redondeada una vez a los centavos, por eso puede diferir en centavos del total del asunto, que redondea por grupo. Si la suma tarda más de 5 segundos, la pantalla te pide acotar el filtro (un asunto, un período más corto). En un asunto, haz clic en el nombre de una columna (**Fecha**, **Trab.**, **Fact.**, **Valor**, **Situación**) para ordenar los registros por ella; en **Todos los asuntos** siguen el orden de la factura dentro de cada asunto. Con un filtro la lista lee sus páginas en orden, desde el inicio o desde el final: el botón de **última página** va directo al final, y desde allí **‹** vuelve página por página; **Ir a la línea** alcanza hasta 5 páginas más allá de las ya leídas, desde cualquiera de los dos lados.

Los campos del registro de horas siguen cada edición de la revisión al instante, incluso **Concluir** el asunto, que marca sus registros como revisados. Una prefactura generada antes de que existieran estos campos no los ofrece en el filtro, y la barra lo avisa, y los filtros guardados que usan esos campos quedan no disponibles por el mismo motivo; para tenerlos, usa **Cancelar y generar de nuevo**. **Marcado como revisado** y **Aprobación** valen solo para registros de horas: **No revisados** nunca lista cuotas ni ajustes. En **Tiempo productivo**, en cambio, una línea que no es de horas cuenta como 0, como en el tiempo revisado. **Tipo de actividad** ofrece también los tipos inactivos, y **Profesional que trabajó** busca a todos los profesionales, incluso los que ya no están. **Oficina** y **Grupo de práctica** son los del período del profesional en el mes del registro, como en la ficha del profesional: quien cambió de oficina en septiembre aparece en la anterior en agosto y en la nueva desde septiembre. Los registros sin profesional que los trabajó (cuotas, ajustes) no tienen oficina ni grupo: quedan fuera tanto de **es uno de** como de **no es uno de**.

**Descripción** busca en el texto de cada registro de horas, por eso vale solo dentro de un asunto (en **Todos los asuntos** la barra lo explica y te pide elegir el asunto) y solo junto con las otras condiciones por **Y**. En un asunto grande la búsqueda se hace por partes: mientras avanza, la fila de totales muestra **x+ encontrados** y el pie **de x+**, y los números crecen hasta que termina el conteo; los registros ya encontrados aparecen desde el inicio. Con Descripción las páginas se leen solo en orden, desde el inicio: avanza con **›**, desplázate por la lista o usa **Ir a la línea** (hasta 5 páginas más allá de las ya leídas); la **última página** no se lee directamente, ni siquiera cuando termina el conteo.

En **Filtros guardados** están los filtros listos (**No revisados**, **Facturable por encima de lo trabajado**, **Editados**) y los tuyos: filtra y usa **Guardar filtro actual…** para guardarlo con un nombre (hasta 20), disponible en cualquier prefactura. El filtro queda en la dirección de la página, así que un enlace copiado muestra los mismos registros, y sigue al pasar de un asunto a otro. En el **Resumen por profesional**, haz clic en el nombre de un profesional para ver sus registros ya filtrados.

### Panel de detalles

**Detalles** (o la tecla **I**, con la lista enfocada) abre y cierra, a la derecha de la lista, el panel con todo sobre el registro enfocado y el asunto. Cuando la pantalla tiene espacio, queda al lado de la lista: la lista de asuntos a la izquierda se recoge (la tecla **[** la muestra de nuevo) y las columnas le dejan lugar hasta caber, sin desplazarse hacia el costado: primero las columnas adicionales, después **Cat.** y **Tarifa**, después **Trab.** y **Situación** (el panel muestra esos campos del registro enfocado; un registro no facturable sigue tachado). En pantallas de 1500 px o más ya viene abierto, y tu elección (abierto o cerrado) queda guardada para ti. En una pantalla angosta se abre sobre el área de trabajo, como una ventana, solo en esa visita. Esc o la × lo cierran y el foco vuelve a **Detalles**.

- **Pestaña Registro**: sigue el registro enfocado en la lista. Muestra cada campo (fecha, facturar como, quién trabajó, categoría, tipo de actividad, los tiempos, tarifa, valor, situación, aprobación y revisión de facturación). Un campo distinto del original muestra **era …** y un ↺ que vuelve solo ese campo (el mismo del ● de la lista); **Volver todo el registro al original** está al final. Abajo vienen la **Descripción** completa, para editarla con espacio (**Ctrl + Enter**, **Guardar descripción** o salir del cuadro la guardan en el registro de horas), las **Instrucciones del registro** a facturación (escríbela y haz clic en **Agregar instrucción**; la escribe quien revisa el asunto o quien puede revisar cualquier prefactura) y el **Historial del registro**: quién cambió qué, de cuánto a cuánto y en qué prefactura, del más nuevo al más antiguo, de a 20 (**Cargar más** trae los anteriores).
- **Pestaña Asunto**: los totales del asunto (bruto, descuentos y neto, para quien ve valores), cuántos registros tiene, cuántos están editados y las horas facturables; los descuentos del asunto; la parte de cada pagador, con la **oficina de facturación** que le emite la factura (con dos pagadores o más, ordena por pagador, porcentaje o neto y usa **Filtrar** para ver solo algunos, también por oficina de facturación); el **flujo de revisión**, con el revisor de turno, quién lo concluyó y quién lo devolvió; y las instrucciones y el texto de la factura del asunto.

## Cambiar los registros

En la página del asunto, el revisor del asunto (o quien revisa cualquier prefactura) cambia los registros allí mismo, como en la prefactura de LegalDesk 12. **El cambio va al propio registro de horas**: si la prefactura se cancela y se genera de nuevo, los cambios se mantienen. Cada cambio queda en el historial del registro, con el antes y el después y el número de la prefactura, y en la pestaña **Historial** de la prefactura.

**En la propia celda.** Fecha, Facturar como, Tipo de actividad, Descripción, Fact. y Prod. se cambian en su celda, como en una planilla: pulsa Enter o F2, haz doble clic, o vuelve a hacer clic en la celda enfocada. En un tiempo o en la fecha, basta empezar a escribir un número. **Tab** guarda y pasa a la siguiente celda editable (Fecha → Facturar como → Tipo de actividad → Descripción → Fact. → Prod. → siguiente registro), **Shift + Tab** vuelve; **Enter** guarda y baja un registro, **Shift + Enter** sube; **Esc** descarta. Hacer clic fuera de la celda también guarda. Mientras guarda, la celda muestra lo que escribiste en cursiva; después muestra el registro recalculado, y el aviso sobre la lista dice qué cambió y el nuevo valor del asunto, con **Deshacer**, que devuelve todo lo que el cambio hizo (un tipo de actividad que pone en cero el tiempo facturable también devuelve el tiempo). Puedes seguir escribiendo: los cambios de un registro se guardan en el orden en que los hiciste.

**Cuando una celda no se puede cambiar**, un mensaje justo debajo dice por qué y qué hacer: por ejemplo, una línea que no es de horas (una cuota de honorario fijo), una línea marcada como revisada, o un perfil sin el permiso para ese cambio (el mensaje nombra el cambio; pide el permiso a un administrador o pide el cambio a un colega que lo tenga). Pulsa Esc o pasa a otra celda para cerrarlo.

- **Fact.** (tiempo facturable) y **Prod.** (tiempo productivo): escribe horas (1,5), h:mm (1:30), minutos (90m) o 1h30. Con ↑ y ↓ el tiempo sube o baja una unidad de tiempo de la firma. El tiempo facturable se redondea hacia arriba a esa unidad y puede superar lo trabajado; 0 no factura nada (**Sin cargo**). El tiempo productivo cuenta en los informes de productividad, nunca supera lo trabajado y no cambia importes; vacío vuelve a seguir lo trabajado. Si tu firma exige una justificación para facturar menos que lo trabajado, se abre un campo justo debajo de la celda: escribe el motivo y pulsa Enter para guardar los dos.
- **Fecha**: escribe solo el día (15, en el mes del registro), día/mes (15/11) o la fecha completa. O elígela en el calendario que se abre bajo la celda: haz clic en el día, o pulsa ↓ para entrar en él, muévete con las flechas (Re Pág y Av Pág cambian el mes) y pulsa Enter; Esc vuelve al texto. Mientras la cambias, la fecha se ve completa, aunque la columna sea angosta. Debe estar dentro del período de honorarios de la prefactura (el calendario solo deja elegir esos días y dice cuál es el período), en un mes que el contrato cubre para el asunto.
- **Facturar como** (el profesional facturado, a cuyo nombre se facturan las horas) y **Tipo de actividad**: se abre una lista en la celda. Escribe parte del nombre o la sigla para filtrar (los acentos no importan), elige con ↑ y ↓ y pulsa Enter o Tab. La lista marca el valor actual con ✓, muestra la categoría de cada profesional en el mes en que termina la prefactura y avisa los tipos que **no facturan tiempo**.
- **Descripción**: el texto que el cliente lee en la factura, en una línea.
- Cuando un cambio no se puede hacer, la celda vuelve a su valor y el motivo aparece justo debajo, por ejemplo "el tiempo productivo no puede superar el trabajado" o "ninguna tarifa se aplica a este profesional en este asunto".
- **Copiar hacia abajo (Ctrl + D)**: marca los registros que recibirán el valor (Espacio, o Shift + ↑ / ↓), enfoca la celda que lo tiene y pulsa Ctrl + D. Con más de 20 registros la pantalla pregunta antes, diciendo cuántos son.
- En **Más**: los mismos campos (para un registro abre la celda; para varios marcados, una ventana con el valor), **Deshacer revisión** y **Volver al original**. Volver al original deshace solo lo que tu perfil permite cambiar (la fecha solo con **Editar la fecha en la revisión**, por ejemplo); lo demás queda como está, y el aviso dice qué quedó. Volver al original también devuelve el tiempo productivo, si tu perfil permite cambiarlo (**Cambiar tiempo productivo**). Cuando todo vuelve al original, la línea deja de aparecer como editada; si algo quedó como estaba, sigue marcada.
- **Marcar como no facturable**: el registro queda en la prefactura, tachado y fuera de los totales, y vuelve con **Marcar como facturable**. La prefactura debe mantener al menos un registro facturable; sin ninguno, cancélala.
- **Marcar como revisado**: un registro revisado (✓) queda de solo lectura en la prefactura. Al intentar cambiarlo, la celda ofrece **Deshacer revisión y editar**, que deshace la revisión y abre la celda en un solo paso, si tu perfil permite deshacer revisiones.

**Qué se editó.** Un registro está **editado** mientras alguno de sus campos es distinto de lo que era cuando entró en la prefactura: tiempo facturable, tiempo productivo, facturable o no, profesional facturado, fecha, tipo de actividad o descripción. Es una comparación, como en LegalDesk 12: si escribes de nuevo el valor original (por ejemplo, 2:00 otra vez en un registro que tenía 2:00), ese campo deja de contar como editado, y cuando ningún campo es distinto la marca desaparece. Marcar como revisado no edita el registro. Un registro editado tiene una barra amarilla a la izquierda y un ● en la columna de marcas, y cada campo cambiado aparece en amarillo, con un triángulo en la esquina; pasa el mouse sobre él para ver el original ("Original: 2,00 h"). La columna **Valor** también queda amarilla cuando el importe es distinto del importe original, aunque solo sea porque cambió el tiempo o la fecha. Haz clic en el ● (o abre el panel de detalles) para ver **qué cambió en este registro**: cada campo con el valor que tenía y un ↺ que vuelve **solo ese campo** al original, y **Volver todo el registro al original** al final (o enfoca el registro y presiona **O**; con varios marcados, O los vuelve todos). Cada campo vuelve solo si tu perfil permite cambiarlo; lo que no puede volver dice por qué. El importe no tiene ↺ propio: vuelve solo cuando vuelven los campos. En la lista de asuntos a la izquierda, **"ed."** dice cuántos registros de cada asunto están editados, y dos clics en la columna **Editadas** muestran primero los asuntos con más registros editados.

**Por qué cambió el importe.** El importe de un registro siempre viene de la tarifa del profesional facturado en el asunto, en el mes del registro: al cambiar el tiempo, la fecha, el tipo de actividad o el profesional, la plataforma recalcula al instante el registro, el asunto, los pagadores y la prefactura. Las tarifas no se escriben aquí. Si no hay tarifa para el nuevo profesional o mes, el cambio se rechaza y nada cambia. Un registro cambiado pasa a usar las tarifas actuales. En un contrato con franquicia, valor mínimo, límite o descuento fijo, la parte que se reparte entre los asuntos aparece como **recalculando** por unos segundos.

**Fechas y aprobación.** En la prefactura, el revisor puede cambiar la fecha y el tipo de actividad aun de un registro aprobado, sin el cierre del timesheet, porque el mes ya está cerrado y ajustar lo que se facturará es trabajo de facturación. La aprobación se mantiene. Fuera de la prefactura, el registro sigue bloqueado para todos.

**Tus propias horas.** Decides la facturación de tus propias horas solo en los asuntos que revisas, y nunca cambias a nombre de quién se facturan.

**Barra de selección.** Con registros marcados, la barra sobre la lista muestra cuántos son, su tiempo facturable y su valor facturable (los no facturables quedan fuera, como en los totales; el valor se suma exacto y se redondea al centavo como en los totales), y las acciones para todos: **Revisado** (R), **No facturable** (N), **Sin cargo** (Supr o Retroceso), **Tipo de actividad**, **Facturar como** y ↺ **Volver al original** (O). En **Más** están los demás campos, **Deshacer revisión**, **Ajustar total de los seleccionados…** e **Instrucción…**, que guarda la misma instrucción a facturación en cada registro marcado (aparece en el panel de detalles y en la pestaña Instrucciones, nunca en la factura; el botón de la ventana dice a cuántos registros va). En una pantalla angosta, Tipo de actividad y Facturar como también pasan a **Más**. Una acción sobre más de 20 registros pregunta antes, diciendo cuántos son; las ventanas de Tipo de actividad, Facturar como e Instrucción ya dicen la cantidad. **Sin cargo** no cobra esos registros y el aviso ofrece **Deshacer**, que le devuelve a cada uno el tiempo facturable que tenía; un registro que cambió después de Sin cargo (por ti o por otro revisor) queda como está, y el aviso dice cuántos volvieron y cuántos quedaron. Sin registros marcados, Supr aplica Sin cargo al registro enfocado (también con Deshacer). Supr, Retroceso, R, N y O funcionan solo con los atajos de una tecla activados. **✕** (o Esc) limpia la selección y vuelve a la barra del registro enfocado.

**Varios a la vez.** Marca registros (o todos los cargados, en la casilla del título) y usa la barra de acciones: cada registro se trata por separado, y el aviso dice cuántos cambiaron y por qué los otros no. Si otro revisor cambió el asunto mientras lo veías, la lista se recarga y la pantalla dice cuántos de los registros elegidos cambiaron mientras tanto: no se guarda nada hasta que elijas **Volver a aplicar**. Al editar una sola celda, tu cambio se guarda igual, siempre que ese registro no haya cambiado; si cambió, la celda lo dice y la lista se recarga para que la revises.

**Teclado.** Haz clic en una celda o usa las flechas para moverte como en una planilla: ↑ y ↓ recorren los registros, ← y → las celdas; Home y End van al inicio y al fin de la fila; PgUp y PgDn avanzan una pantalla; Ctrl + Home y Ctrl + End van al primer y al último registro. Espacio marca; Shift + ↑ / ↓ extiende la selección; Enter, F2 o un número cambian la celda enfocada; Tab y Enter guardan y avanzan; Ctrl + D copia a los marcados; R marca como revisado; N, como no facturable; O vuelve al original; Supr (o Retroceso) pone en cero el tiempo facturable; Esc cancela o limpia la selección; ? muestra los atajos. R, N, O, Supr, Retroceso y ? son atajos de una tecla: si los desactivas en **Ayuda**, usa los botones de la barra.

## Ajustar un total

Cuando un asunto, el trabajo de un profesional o toda la prefactura debe sumar un valor acordado (un recorte, un tope prometido al cliente), escribe el nuevo total y la plataforma **reparte la diferencia entre los registros**, como en LegalDesk 12.

**Dónde está.**

- **El asunto**: en la barra del asunto, **Más › Ajustar total del asunto…**.
- **Registros marcados**: marca los registros y usa **Más › Ajustar total de los seleccionados…** (hasta 500).
- **Un registro**: enfoca el registro y usa **Más › Ajustar valor del registro…**; el valor escrito se convierte en tiempo facturable.
- **Un profesional**: en la pestaña **Profesionales**, en **Acciones › Ajustar total…** de la fila (la categoría y la tarifa de esa fila, en todos los asuntos de la prefactura).
- **La prefactura**: el botón **Ajustar total**, arriba en la página.

**Cómo funciona.** La ventana se abre con el **total actual** del alcance (los honorarios por tiempo, antes de los descuentos y topes del acuerdo). Escribe el nuevo total. Calcula una **vista previa** sola, o con **Calcular**, y muestra el total obtenido, cada registro ajustado con su tiempo y valor antes → después, los registros que no cambian y el motivo, y el neto de cada asunto después (o **recalculando**, cuando el acuerdo tiene franquicia, valor mínimo o tope). **Aplicar** solo está disponible con la vista previa del valor escrito; si otro revisor cambia un asunto mientras tanto, la vista previa se rehace y la ventana te pide revisarla de nuevo.

**La regla.** La diferencia entre el total actual y el nuevo se divide entre los registros **en proporción al valor de cada uno**. La parte de cada registro se convierte en tiempo con su tarifa y se redondea a la **unidad de tiempo más cercana** (la mitad hacia arriba). El valor de cada registro sale del nuevo tiempo por la tarifa, como siempre.

**Por qué cambian las horas.** El cliente ve menos (o más) horas, a las mismas tarifas: es lo que hace LegalDesk 12 al editar el total. El **tiempo trabajado nunca cambia**: solo cambia el tiempo facturable. El tiempo original y el revisado quedan en el historial de cada registro, para auditorías y para la facturación electrónica, cuando el cliente revisa las horas.

**Por qué el total puede quedar un poco lejos del objetivo.** Como el tiempo avanza en unidades de tiempo enteras, la suma no siempre coincide exactamente. La diferencia (el residuo) aparece en la vista previa y nunca se esconde en un registro. Ejemplo, con una unidad de 6 minutos: un asunto de 2.200,00, con 400,00 de una reunión con el cliente que no se ajusta; objetivo 2.050,00. La ventana muestra "Total obtenido 2.040,00; objetivo 2.050,00 (−10,00): el tiempo avanza en unidades de 6 minutos". Para acercarte más, ajusta un registro a mano.

**Registros que no cambian.** La vista previa lista cada uno con su motivo:

- su tipo de actividad está marcado **No ajustar al editar el total** (por ejemplo, reuniones con el cliente), en Administración › Tipos de actividad;
- el registro está **marcado como revisado**;
- son **tus propias horas** en un asunto que no revisas;
- su tipo de actividad **no factura tiempo**;
- el registro **no tiene tarifa por hora**;
- el asunto **no lo puedes cambiar** (concluido, o de otro revisor).

Si el nuevo total queda **por debajo** del valor de esos registros, los demás van a **cero**, nunca a menos. Si ningún registro puede cambiar, la ventana dice que no hay nada que ajustar.

**Permisos.** Bajar un total pide **Reducir totales en la revisión**; subirlo pide **Aumentar totales en la revisión**. También necesitas **Ver importes de facturación** y **Editar tiempo facturable**, y ser el revisor del asunto (o **Revisar cualquier prefactura**). Una acción no disponible dice por qué.

**Deshacer.** Después de aplicar, el aviso trae **Deshacer**, que devuelve el tiempo de todos los registros ajustados. Si uno de esos registros se cambió después, se rechaza y nada cambia: deshaz antes el cambio más reciente. Deshacer no pide justificación, aunque tu firma la exija al recortar tiempo: solo devuelve el tiempo que los registros tenían antes.

**Qué cambia en cada alcance.**

- **Un registro**: el valor que escribes se convierte en su tiempo facturable.
- **Registros marcados**: la diferencia se reparte **solo entre los registros marcados**; los demás registros del asunto quedan como están.
- **El asunto**: entre todos los registros de horas del asunto.
- **Un profesional**: solo entre los registros de esa fila (el profesional, con su categoría y tarifa), en todos los asuntos; los de otros profesionales quedan como están.
- **La prefactura**: entre todos los registros de horas de todos los asuntos.

**Hasta 500 registros por vez.** Si el alcance tiene más registros de horas, ajusta el total de un asunto, de un profesional o de registros marcados. La acción queda desactivada cuando el asunto, la fila del profesional o la prefactura ya tiene más de 500 registros, y dice cuántos son: en un menú, el motivo aparece justo debajo de la acción; en el botón **Ajustar total** de arriba de la página, haz clic en él para leer el motivo.

## Instrucciones y textos de la factura

En la pestaña **Instrucciones** de la prefactura y en la página de cada asunto puedes dejar tres tipos de texto:

- **Instrucción a facturación**: una nota interna para el equipo de facturación ("facturar recién en enero", "revisar la orden de compra"). No se imprime en la factura. Puede haber varias, en la prefactura o en un asunto.
- **Texto de la factura**: la redacción impresa en la factura, uno para la prefactura y uno para cada asunto.
- **Frase de servicio**: la frase que describe el servicio en la factura de servicios, una para la prefactura y una para cada asunto.

**Quién los ve y dónde aparecen.** Quien puede abrir la prefactura ve todas sus instrucciones y textos; quien tiene el permiso **Revisar cualquier prefactura** los escribe, edita y elimina, y también el revisor de un asunto, en las instrucciones y textos de ese asunto mientras está abierto. La pestaña **Instrucciones** de la prefactura muestra todo, cada uno con la indicación de dónde vale: toda la prefactura o un asunto. La página de un asunto muestra solo las instrucciones y los textos de ese asunto. Escribe en la pestaña **Instrucciones** lo que vale para toda la prefactura, y en la página del asunto lo que vale para él. Las instrucciones a facturación nunca se imprimen en la factura; el texto de la factura y la frase de servicio son los que se imprimirán cuando se emita la factura.

**Componer a partir de las descripciones** arma el texto de la factura del asunto con las descripciones de sus registros, en orden de fecha, separadas por punto; **Usar la redacción del acuerdo** trae la redacción guardada en el acuerdo de facturación. En ambos casos el texto aparece en el cuadro para que lo revises, y solo se guarda cuando haces clic en **Agregar**. Un texto tiene hasta 4.000 caracteres; si las descripciones pasan de eso, la composición se detiene en el límite y lo avisa.

**Replicar a los asuntos** copia el texto de la factura de la prefactura a sus asuntos. El asunto que ya tiene texto propio lo conserva, salvo que marques **Reemplazar también el texto de los asuntos que ya tienen uno**.

Cada instrucción muestra quién la escribió y cuándo. Las ediciones y eliminaciones quedan en el **Historial** de la prefactura, con un extracto del texto antes y después. Solo puedes escribir mientras la prefactura está en revisión.

En la pestaña **Instrucciones**, **Ordenar** pone la lista por fecha, tipo, nivel o quién escribió, y **Filtrar** muestra solo un nivel (prefactura, asunto, registro, pagador o cuota), un tipo, quién escribió o un trozo del texto. El orden y el filtro quedan en la dirección de la página; la prefactura conserva todas las instrucciones.

## Exportar

**Exportar** en la lista genera una planilla de las prefacturas del filtro y la pestaña actuales; **Exportar registros** en una prefactura, una planilla con todos sus registros, con asunto, profesional, tipo de actividad, descripción y horas. Las exportaciones grandes se preparan en segundo plano y quedan en **Mis exportaciones**. Sin el permiso para ver importes, las columnas de importes salen en blanco.

## Los valores cambiaron desde la generación

Si la tarifa de algún registro cambia después de generar la prefactura (por ejemplo, un tarifario corregido), la prefactura muestra el aviso **Los valores cambiaron desde la generación** con la diferencia. La prefactura no cambia sola: lo que se revisó sigue igual. Para usar los valores nuevos, usa **Cancelar y generar de nuevo**: la prefactura se cancela con el motivo y un nuevo lote genera la prefactura del acuerdo para el mismo período. Solo está disponible con el acuerdo activo. Si el nuevo lote no puede empezar, la pantalla avisa que la prefactura ya se canceló y ofrece **Generar de nuevo**, con el mismo acuerdo y el mismo período.

## Cancelar una prefactura

**Cancelar prefactura** pide el motivo (hasta 2.000 caracteres). Sus registros quedan disponibles para la próxima generación, sus cuotas vuelven a pendientes y sus períodos de valor mínimo se cobran de nuevo en la próxima generación. Lo que reservó del tope general vuelve al tope, y lo que llevó al saldo a facturar o usó de él se deshace. La prefactura cancelada queda en **Canceladas**, con su historial, y no vuelve: la próxima generación crea una nueva. Los pendientes de facturación no cambian.

## Enviar a borrador

Cuando todos los asuntos están concluidos, la prefactura queda **Revisada**. Luego:

- **Enviar a borrador** la deja **Enviada a borrador**: la revisión queda cerrada y facturación puede emitir los [borradores](/draft-invoices). No se puede enviar mientras se está recalculando, ni con **Los valores cambiaron desde la generación** pendiente.
- **Emitir borradores** abre una ventana con lo que se emitirá: un borrador por pagador, cada uno con su importe neto, su vencimiento y de dónde vino la condición de pago, la serie y el primer número (cuando un pagador tiene [oficina de facturación propia](/billing-arrangements), cada fila muestra su oficina y el número que recibirá), y los tipos de cambio mantenidos con su antigüedad. Puedes cambiar un vencimiento (nunca a antes de hoy). Los borradores se emiten en segundo plano, todos los pagadores juntos, y la prefactura pasa a **Borrador emitido**, con los números de los borradores en su página.
- **Retirar** lleva una prefactura enviada a borrador a **En ajuste**, con la instrucción de qué ajustar. **Volver a revisión** la reabre, en el estado que tengan sus asuntos.
- **Anular borradores y ajustar** anula todos los borradores de la prefactura, conservando sus números, y la deja en ajuste con tu instrucción.

Una prefactura enviada a borrador o en ajuste todavía se puede anular; una con borradores emitidos, solo después de anular sus borradores.

### Cuando no se pueden emitir los borradores

La ventana de emisión dice el motivo y mantiene **Emitir borradores** deshabilitado hasta que se resuelva. No se usa ningún número cuando la emisión se rechaza:

- **Un pagador no tiene dirección.** Agrégala en el registro de la persona; el borrador guarda la dirección con la que se emitió.
- **Sin oficina de facturación.** Los borradores se numeran en la serie de la oficina de facturación de la prefactura: la [oficina de facturación](/billing-arrangements) que tenía su acuerdo cuando se generó la prefactura (o, para un pagador con oficina propia, la que ese pagador tenía entonces), que no cambia en la revisión. Un acuerdo sin oficina de facturación ni siquiera genera prefactura; si ves este aviso, indica la oficina de facturación en el acuerdo, anula la prefactura y genera otra.
- **La oficina no tiene una serie de borradores activa** (o de facturas, al emitir facturas). El aviso dice qué oficina y qué documento, y **Crear la serie de esta oficina** abre Administración › Series de facturas filtrada por esa oficina, con la nueva serie completada: revísala y guarda. Si tu perfil no administra series, el aviso dice que se lo pidas a quien las administra.
- **Gastos en la prefactura.** Las prefacturas con gastos todavía no pueden ir a borrador.
- **La división entre pagadores vino de la migración.** Genera la prefactura de nuevo, para que la parte de cada pagador se calcule a partir de sus asuntos.
- **Importe neto negativo para un pagador.** Los descuentos mayores que los honorarios no se pueden facturar; ajústalos. Un neto de cero se emite y se numera.

Si la prefactura cambia después de tu clic (alguien la retira, la modifica o la vuelve a enviar antes de que se emitan los borradores), la emisión se rechaza por desactualizada: abre la ventana de nuevo y revisa los nuevos importes. Mientras la emisión espera, la página y la lista muestran **Emisión en cola desde** la hora del clic; **Emitiendo…** aparece solo cuando el procesamiento en segundo plano la empieza. Si no responde, un aviso dice desde cuándo y que no se emitió nada: pide al administrador del sistema que lo revise, y la emisión empieza sola cuando vuelva. Si espera más de 2 minutos con el procesamiento activo, el aviso dice que está ocupado. Mientras una emisión de la prefactura está en cola o en curso, **Emitir** queda desactivado con el motivo, para que un segundo clic no ponga otra en cola.

Cuando se emiten varias prefacturas juntas, cada una se emite o se rechaza por sí sola: si una falla por un error del sistema, se intenta dos veces más y, si sigue fallando, queda rechazada (**la emisión falló**) sin usar ningún número, y las demás siguen con normalidad. Vuelve a emitirla más tarde; si falla otra vez, avisa a soporte.

### Oficina de facturación

El encabezado de la prefactura muestra su **Oficina de facturación** (código y nombre): los borradores y las facturas se numeran en su serie. Un pagador con oficina de facturación propia se numera en la serie de su oficina, y la ventana de emisión muestra la oficina de cada pagador. Cuando la prefactura está revisada o enviada y una de estas oficinas no tiene serie activa del documento, la página lo avisa antes del clic y **Emitir** queda desactivado con el motivo; no se numera nada hasta que la serie exista.

## Enviar a facturar

Cuando la prefactura revisada no necesita borrador, **Enviar a facturar** la deja **Enviada a facturar**: la revisión queda cerrada y facturación emite las facturas directamente, sin borrador. Una prefactura cuyo acuerdo pide borrador antes de la factura solo puede enviarse a borrador.

- **Emitir facturas** abre la misma ventana de los borradores: una factura por pagador, con el importe neto, el vencimiento, la serie y el primer número. La serie es la de facturas de la oficina de facturación: la de moneda extranjera cuando la prefactura no está en reales y la oficina numera esas facturas aparte, la de honorarios cuando numera los honorarios aparte, si no la serie estándar. Las facturas se emiten en segundo plano, todos los pagadores juntos, y la prefactura pasa a **Facturada**, con los números de las facturas en la página. Luego, los registros de horas de la prefactura pasan a **Facturado**, apuntando a la factura; en una prefactura grande esto tarda unos minutos, y la página muestra el avance mientras tanto. Hasta que termine, los registros siguen bloqueados en la prefactura, como antes.
- Al emitir, las cuotas de honorario fijo, los períodos de valor mínimo y los períodos de excedente (acuerdo mixto) de la prefactura quedan facturados y no vuelven en otra prefactura; lo que reservó del tope general pasa a ser consumo del tope, sin cambiar lo que queda.
- **Retirar** también lleva una prefactura enviada a facturar a **En ajuste**, con la instrucción de qué ajustar.

El número de una factura es definitivo, y en una serie un número mayor nunca tiene una fecha de emisión anterior. La emisión es con la fecha del día según el reloj del servidor (en los últimos minutos antes de la medianoche, una factura puede llevar ya el día siguiente, cuando su serie ya numeró ese día). Si el día cambia mientras se emiten las facturas, llevan el nuevo día, pero una factura nunca pasa al mes siguiente, que es otro mes para el cierre de la oficina: en ese caso la emisión se rechaza, sin usar número, y basta con emitir de nuevo en el nuevo mes. Una prefactura facturada no se puede anular.

### Emitir varias prefacturas de una vez

En la pestaña **Enviadas** de la lista, filtra las prefacturas (por cliente, acuerdo, lote o período) y elige **Emitir…**. La ventana muestra cuántas están enviadas a facturar y cuántas a borrador; elige **Facturas** o **Borradores** y confirma. La emisión empieza solo si los filtros aún encuentran la misma cantidad de prefacturas que mostró la ventana: si alguien envía o retira una prefactura mientras tanto, la emisión no empieza, las cantidades se actualizan y las revisas antes de emitir de nuevo. Toda prefactura emitida cumple tus filtros y está enviada para el documento que elegiste; una retirada después de que confirmas se rechaza, no se emite. Una prefactura que otra emisión todavía tiene en cola o en curso no se vuelve a poner en cola: queda rechazada (**ya se está emitiendo**) y las demás se emiten normalmente. Caben hasta 5.000 prefacturas de una vez; para más, filtra y emite por partes. La emisión corre en segundo plano y la barra dice, al final, cuántas se emitieron y cuántas se rechazaron; abre una rechazada para ver el motivo.

Antes de confirmar, la ventana revisa las prefacturas y dice cuántas se pueden emitir ahora y cuántas serían rechazadas, por motivo, con el número de algunas para abrir: oficina sin serie activa del documento (con el enlace para crearla), prefacturas que otra emisión ya está emitiendo, o que todavía se están recalculando. Si ninguna se puede emitir, el botón queda desactivado con el motivo. Mientras la emisión está en cola, el aviso dice desde cuándo y, si el procesamiento en segundo plano no responde, que no se emitió nada y que hay que pedir al administrador del sistema que lo revise; después muestra el avance. Al final, el aviso dice cuántas se emitieron y cuántas se rechazaron, agrupa las rechazadas por motivo y enlaza cada una.

## Quién puede

- **Ver prefacturas**: abrir la lista y las prefacturas.
- **Generar prefacturas**: iniciar lotes, seguirlos, reprocesarlos y cancelarlos. Cada lote lo ve quien lo inició.
- **Ver los lotes de prefacturas de todos**: ver también los lotes que iniciaron otras personas. Sin ese permiso, **Ver lote** no está disponible en los lotes de otros y dice por qué.
- **Revisar mis asuntos en prefacturas**: entrar en el flujo de revisión de tus asuntos cuando se genera la prefactura, recibir asuntos delegados y pedidos de segunda revisión y, como revisor del asunto, concluir, reabrir, pasar, delegar, pedir segunda revisión y escribir sus instrucciones y textos mientras está abierto; ver las prefacturas que revisas en **Mis revisiones**. Viene en el Sócio revisor, el Gerente jurídico y el Coordenador.
- **Revisar cualquier prefactura**: concluir y reabrir cualquier asunto, no solo los tuyos; escribir, editar y eliminar las instrucciones y los textos de la factura de cualquier prefactura en revisión y de cualquiera de sus asuntos, y replicar el texto de la factura a los asuntos. También vale como **Revisar mis asuntos en prefacturas**.
- **Revisar horas por asunto**, **Editar tiempo facturable**, **Editar la descripción en la revisión**, **Editar la fecha en la revisión**, **Cambiar tipo de actividad en la revisión**, **Editar tiempo productivo**, **Cambiar el profesional facturado** y **Definir si las horas son facturables**: cada cambio de un registro en la prefactura pide el suyo, en los asuntos que revisas (o en todos, con **Revisar cualquier prefactura**). El Sócio revisor y el Faturista ya los traen todos; el Administrador de faturamento, todos menos **Cambiar el profesional facturado**; una acción sin su permiso queda no disponible y dice por qué.
- **Reducir totales en la revisión** y **Aumentar totales en la revisión**: ajustar el total de un registro, de registros marcados, de un asunto, de un profesional o de la prefactura, hacia abajo o hacia arriba (ver **Ajustar un total**).
- **Delegar revisiones de otros**: delegar asuntos de otros revisores y **Asumir**.
- **Retirar y devolver prefacturas**: **Devolver al revisor** un asunto concluido, con una instrucción.
- **Cancelar prefacturas**: separado de la revisión, como en LegalDesk 12.
- **Enviar prefacturas**: **Enviar a borrador** y **Enviar a facturar**. **Emitir borradores** y **Anular borradores** emiten los borradores de una prefactura enviada y los anulan para ajustarla; **Retirar y devolver prefacturas** también retira una prefactura enviada, y **Revisar cualquier prefactura** la vuelve a revisión.
- **Emitir facturas**: emitir las facturas de una prefactura enviada a facturar. Viene en el Faturista y en el Administrador de faturamento.
- **Ver importes de facturación**: sin ese permiso, la pantalla muestra horas, asuntos y estados, pero ningún importe.
