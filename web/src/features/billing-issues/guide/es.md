# Pendientes de facturación

Un **pendiente de facturación** es algo que impide al estudio facturar correctamente un trabajo. LegalDesk no factura mal ni deja el trabajo atrás en silencio: registra el pendiente, indica la causa y muestra dónde corregirla. Está en **Facturación › Pendientes de facturación**.

## Qué aparece hoy

- **Registros sin acuerdo de facturación**: un asunto tiene registros sin facturar de un tipo (honorarios, servicios tarifados, gastos u honorarios de éxito) en un mes que ningún [acuerdo de facturación](/billing-arrangements) cubre. No van a ninguna prefactura hasta que un acuerdo los cubra. El pendiente se abre apenas se guarda el registro, y también en la revisión de cada noche.
- **Asunto hijo fuera del acuerdo del principal**: un asunto hijo se factura con los acuerdos del asunto principal, pero uno de sus tipos de registro no se pudo mover al acuerdo del principal en la verificación nocturna (por ejemplo, porque el mes ya está en una prefactura). Cambia el acuerdo en la tarjeta Facturación: el pendiente se resuelve en la verificación siguiente.
- **Acuerdo creado automáticamente**: un asunto quedó sin ningún acuerdo (por ejemplo, por una falla al crearlo) y LegalDesk creó su acuerdo propio. Abre el acuerdo, revisa pagadores y condiciones y guárdalo: el pendiente se resuelve.

La generación de prefacturas también registra aquí lo que impide la prefactura de un acuerdo. Ese **acuerdo queda sin prefactura**, y los demás del lote siguen normalmente. Reúne todas las causas que encuentra de una vez, para que las corrijas en una sola pasada:

- **Sin tarifa en la tabla**, **sin período del profesional** o **asunto sin tabla de honorarios**: algún registro no tiene tarifa horaria. La pendiente dice cuántos registros y profesionales.
- **Monedas distintas**: las horas de un asunto están en tablas de monedas distintas; usa una sola tabla por asunto.
- **Falta el tipo de cambio**: la prefactura debe convertir un importe (horas de una tabla en otra moneda, una cuota, un valor mínimo, un tope o un pagador en otra moneda) y el par no tiene cotización el día anterior a la generación ni en los días hábiles previos. La pendiente indica el par y el día; ingresa la cotización en Tipos de cambio e índices y vuelve a generar.
- **Descuentos mayores que el monto**: los descuentos del acuerdo superarían los honorarios.
- **Acuerdo incompleto**, **honorario fijo incompleto** o **cuota sin aprobar**: falta algo en el acuerdo, o exige aprobar las cuotas y una que vence en el período aún no se aprobó.
- **Horas esperando revisión por asunto**: el despacho activó **Retener prefacturas hasta la revisión por asunto** (en Configuración) y algún registro del período aún no se revisó.
- **Valores de los registros en actualización**: un cambio de tarifa horaria todavía se estaba aplicando; genera de nuevo en unos minutos.
- **Índice de reajuste sin valor**: el acuerdo actualiza el fijo por un índice y falta el valor de un mes que la actualización necesita. La pendiente indica el índice y los meses; ingresa o importa el valor en Tipos de cambio e índices y vuelve a generar. Un mes sin valor nunca cuenta como 0%.
- **Forma de cobro aún no disponible**: pendiente de versiones anteriores, cuando la actualización del fijo todavía no se calculaba. Hoy todas las formas de cobro se atienden, y esas pendientes se resolvieron automáticamente.
- **Muchos períodos de valor mínimo a la vez**: más de tres períodos terminaron sin cobrarse (la referencia inicial del fijo está en el pasado). En el acuerdo, usa **Cobrar los períodos** o cambia la referencia inicial.
- **Tope del contrato agotado**: todo el tope general del acuerdo ya se facturó o está en prefacturas abiertas, y el estudio no emite prefacturas con el tope agotado (**Configuración › Topes**). Las horas siguen por facturar. Aumenta el tope en el acuerdo, anula una prefactura que reservó parte de él (el monto vuelve al tope) o activa la emisión con tope agotado: la prefactura sale en cero y factura las horas.
- **Consumo del tope traído del sistema anterior por revisar**: el tope general vino del sistema anterior, pero lo que ya se facturó allí todavía no se trajo; hasta la próxima carga, el acuerdo no se factura, para no cobrar por encima del tope.
- **Los saldos del tope no cuadran**: la revisión de cada noche suma los movimientos del tope de cada acuerdo; cuando el total no coincide con lo consumido o con el saldo a facturar que muestra el acuerdo, abre esta pendiente. No se corrige nada solo: avisa a soporte. Cuando los montos vuelven a cuadrar, se resuelve.
- **Moneda migrada sin código ISO por confirmar**: la moneda del acuerdo, o la de un tarifario que usan sus asuntos, vino del sistema anterior sin código ISO, y la carga guardó la moneda predeterminada del estudio solo para no perder el registro. El acuerdo no se factura hasta que alguien la confirme: en el acuerdo, elige la moneda o marca **Confirmar moneda** y guarda; en el tarifario, usa **Confirmar moneda**. Guardar otra cosa en el acuerdo no confirma la moneda.

Corregida la causa, la próxima generación de prefacturas de ese acuerdo la genera y la pendiente se resuelve sola.

## Dónde corregir

Cada pendiente indica **dónde corregir**. Usa **Acciones › Corregir** para ir directo a la pantalla:

- Registros sin acuerdo: el asunto, en el recuadro **Facturación**, con **Cambiar acuerdo…**. Apenas un acuerdo cubre el mes, el pendiente se resuelve solo. También se resuelve cuando los registros salen de ese mes o se facturan.
- Asunto hijo fuera del acuerdo del principal: la tarjeta Facturación del asunto.
- Acuerdo creado automáticamente: el propio acuerdo de facturación.

El recuadro **Facturación** del asunto también lista los meses sin acuerdo, con un enlace a sus pendientes.

## Verificar de nuevo

**Acciones › Verificar de nuevo** revisa al instante el asunto del pendiente, sin esperar la revisión de la noche. La pantalla indica si el pendiente se resolvió o sigue abierto. Como puede reabrir o resolver pendientes, es de quien puede descartarlos.

## Descartar y reabrir

Si el trabajo no se debe facturar ahora (por ejemplo, "El cliente pidió no facturar este mes"), usa **Acciones › Descartar** e indica el motivo. El pendiente sale de la pestaña **Abiertos** y pasa a **Descartados**, con quién lo descartó, cuándo y por qué.

- El descarte vale para los registros que existían cuando lo descartaste. Si después se **agrega o modifica** algún registro de ese asunto, tipo y mes, el pendiente se **reabre** solo, aunque ahora haya menos registros, para que no se pierda trabajo nuevo.
- Si un acuerdo pasa a cubrir el mes (o los registros se facturan), el pendiente descartado queda **Resuelto**, y el historial conserva el descarte y su motivo.
- **Acciones › Reabrir** devuelve un pendiente descartado a **Abiertos**.
- **Acciones › Historial** muestra todo lo que pasó con el pendiente: cuándo se abrió, quién lo descartó y con qué motivo, cuándo se reabrió o se resolvió.

## Quién ve y quién descarta

- Ver la lista: perfiles con el permiso **Consultar pendientes de facturación** (de fábrica, Faturista, Sócio revisor y Administrador de facturación; el Administrador siempre).
- Descartar, reabrir y verificar de nuevo: perfiles con **Descartar y reabrir pendientes de facturación** (de fábrica, el Faturista; el Administrador siempre).

El Administrador del estudio puede cambiarlo en **Administración › Perfiles**.

## En Inicio

El widget **Pendientes de facturación** muestra cuántos pendientes están abiertos, por tipo. Haz clic en un tipo para abrir la lista filtrada por él.

## Filtrar y exportar

- **Pestañas**: Abiertos, Resueltos, Descartados y Todos, cada una con su cantidad.
- **Por tipo**: haz clic en un tipo para ver solo ese; haz clic de nuevo para quitar el filtro.
- **Cliente**: elige un cliente en el campo junto a los filtros.
- **Filtro avanzado**: asunto, tipo de registro, mes, fecha de apertura, quién lo abrió y cantidad de registros. Cada condición se vuelve una etiqueta; haz clic en su × para quitarla.
- La lista muestra primero los más recientes. Usa **Más antiguos** y **Más recientes** para pasar de página.
- **Exportar** genera un archivo CSV (se abre en Excel) con los pendientes del filtro y la pestaña actuales. Los archivos grandes se preparan en segundo plano y quedan en [Mis exportaciones](/exports).
