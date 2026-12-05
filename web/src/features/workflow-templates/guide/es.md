# Modelo de operación

En **Administración › Modelo de operación**, los administradores del estudio eligen **cómo factura el estudio**. Un modelo ajusta, en un solo paso, los permisos de los **perfiles que vienen listos** (Socio revisor, Abogado, Facturador y los demás) y algunas configuraciones de facturación. Antes de aplicar, ves cada cambio y eliges cuáles aplicar; puedes cambiar de modelo cuando quieras.

## Qué es un modelo de operación

Un modelo de operación es un punto de partida para los perfiles del estudio: quién genera las prefacturas, quién las revisa, quién emite los borradores de factura. No crea reglas ocultas: una vez aplicado, LegalDesk funciona solo con los permisos de cada perfil y las configuraciones, exactamente como si hubieras marcado las mismas casillas en **Administración › Perfiles**. Por eso puedes ajustar cualquier perfil a mano después.

El encabezado de la pantalla dice qué modelo está aplicado, en qué versión, cuándo y por quién, y cuántos **ajustes del estudio** se hicieron desde entonces. Mientras no se haya aplicado ningún modelo, los perfiles siguen el estándar de LegalDesk, que es igual a **Facturación centralizada**.

## ¿Facturación centralizada o estudio pequeño?

|                                                                      | Facturación centralizada                                                                                               | Estudio pequeño                                            |
| -------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------- |
| **Genera las prefacturas**                                           | Facturador y Administrador de facturación                                                                              | También el Socio revisor y el Abogado                      |
| **Revisa las prefacturas**                                           | Cada socio, gerente jurídico o coordinador revisa los asuntos de los que es responsable; facturación revisa cualquiera | El Socio revisor y el Abogado revisan cualquier prefactura |
| **Envía a facturar y emite los borradores de factura**               | Facturador y Administrador de facturación                                                                              | También el Socio revisor y el Abogado                      |
| **Registra clientes y asuntos**                                      | Facturador y Administrador de facturación                                                                              | También el Socio revisor y el Abogado                      |
| **Cancela prefacturas, cambia acuerdos de facturación y tarifarios** | Facturador y Administrador de facturación                                                                              | También el Socio revisor (el Abogado no)                   |

**Facturación centralizada** es para el estudio con un equipo de facturación: ese equipo genera y emite, y cada socio solo revisa sus asuntos. **Estudio pequeño** es para el estudio sin ese equipo, donde abogados y socios hacen todo; los actos que no tienen vuelta atrás o que valen para todo el estudio quedan solo con el socio, que además cambia los tipos de honorario y revisa las horas de cualquier asunto. Los dos modelos dejan iguales las configuraciones de facturación.

En cada tarjeta, **Quién hace qué** muestra los perfiles de cada paso y **Ver detalles** abre la lista completa de permisos de cada perfil, con los mismos nombres de la pantalla de Perfiles.

## Responder las preguntas

¿No sabes qué modelo elegir? Haz clic en **Responder 5 preguntas** (aquí o en el aviso de Inicio). Son cinco preguntas, una a la vez:

1. ¿Quién genera las prefacturas?
2. ¿Quién revisa la prefactura de cada asunto?
3. ¿Toda prefactura debe revisarse antes de facturar?
4. ¿Quién emite borradores y facturas?
5. ¿Los abogados y socios también registrarán cobros y harán la cobranza?

La primera respuesta elige el modelo; las otras ajustan lo que cada perfil puede hacer. Al final, LegalDesk muestra la sugerencia (el modelo y cada ajuste, con el perfil y el permiso) y **Ver vista previa** abre la vista previa de siempre: nada cambia hasta que aplicas, y puedes desmarcar cualquier ítem.

Algunas respuestas solo valen cuando la función correspondiente esté disponible; la pregunta lo avisa cuando es así. Las mismas respuestas dan siempre la misma sugerencia.

Los ajustes que vienen de las respuestas quedan marcados como **ajuste del estudio**: si después aplicas el modelo sin responder las preguntas, empiezan desmarcados y solo se deshacen si los marcas. Para cambiar una respuesta, responde las preguntas de nuevo. El historial muestra las respuestas de cada aplicación.

## Elegir o cambiar el modelo

1. Haz clic en **Elegir este modelo** (o **Aplicar de nuevo**, en el modelo ya aplicado).
2. La vista previa muestra, para cada perfil que viene listo, lo que gana (**+**) y lo que pierde (**−**), y después las configuraciones, con el valor actual y el nuevo. El contador dice cuántos cambios se aplicarán.
3. Desmarca lo que no quieras aplicar. Algunos cambios van juntos: quien puede modificar algo necesita poder verlo, así que marcar un permiso de modificación marca también el de consulta, y desmarcar una consulta desmarca lo que depende de ella.
4. Haz clic en **Aplicar**. La pantalla confirma cuántos permisos y configuraciones cambiaron y cuántos ajustes del estudio se mantuvieron.

Si la vista previa dice **Nada que cambiar**, el estudio ya sigue el modelo. Si otra persona modificó un perfil o las configuraciones mientras la vista previa estaba abierta, no se aplica nada: la pantalla avisa y muestra la vista previa actualizada para que la revises y apliques de nuevo.

Cada aplicación queda en el **Historial**, con quién la aplicó, cuándo, qué se aplicó y qué se mantuvo. En el historial de **Administración › Perfiles**, los cambios hechos por el modelo aparecen con "por el modelo …".

## Qué pasa con los ajustes del estudio

Un **ajuste del estudio** es algo que el estudio decidió y el modelo no: un permiso marcado o desmarcado a mano en un perfil que viene listo, o una configuración que vino del sistema anterior en la migración ("valor del sistema anterior"). En la vista previa, un ajuste aparece marcado como **ajuste del estudio**, con la fecha y quién lo hizo, y **empieza desmarcado**: el modelo nunca deshace lo que el estudio cambió, salvo que lo marques.

El modelo tampoco toca nunca:

- los **perfiles creados por el estudio**;
- el perfil **Administrador**;
- los perfiles de cada usuario (quién tiene qué perfil).

Si el estudio eliminó un perfil que viene listo, la vista previa lo avisa y el modelo no lo vuelve a crear; el resto se aplica. Si, después de aplicar, ningún perfil además del Administrador pudiera hacer algún paso (generar, revisar, enviar a facturar o emitir), la vista previa lo avisa antes.

Un perfil que viene listo y al que el estudio le permitió gestionar perfiles es **privilegiado**: solo quien actúa con el perfil Administrador puede modificarlo mediante un modelo. Para los demás, sus cambios aparecen bloqueados, con el motivo.

## Prefacturas sin revisor aparte en un estudio pequeño

En un estudio pequeño, quien factura también revisa. Para revisar las prefacturas de sus propios asuntos, el abogado tiene que poder ser el socio responsable del asunto: en **Profesionales**, marca su profesional como **Socio** o **Revisor**. Aun revisando, modifica la facturación de sus propias horas solo en los asuntos que revisa, y nunca cambia a nombre de quién se facturan.

## Cuando el modelo tiene una versión nueva

LegalDesk puede publicar una versión nueva de un modelo, por ejemplo cuando llega una función nueva. La pantalla muestra **Hay una versión nueva de este modelo** con **Ver qué cambia**, que abre la vista previa de la versión nueva. **Nada cambia hasta que la apliques.**

## Quién puede aplicar un modelo

Necesitas los dos permisos **Gestionar perfiles y los perfiles de los usuarios** y **Configurar campos y pantallas**, porque un modelo cambia perfiles y configuraciones. Quien tiene solo uno de ellos ve el ítem del menú bloqueado, con el motivo.

La primera vez, el administrador ve en **Inicio** la pregunta "¿Cómo factura el estudio?". **Elegir modelo** abre esta pantalla; **Decidir después** oculta el aviso solo para ti.
