# Perfiles

Un **perfil** reúne **permisos**: lo que un usuario puede hacer en LegalDesk. Cada usuario puede tener **varios perfiles** y elige con cuál actúa **arriba a la derecha** de la pantalla; solo valen los permisos del **perfil activo**. Quien no tiene perfil actúa con el **perfil predeterminado**.

## Cambiar de perfil

1. Haz clic en el nombre de tu perfil, arriba a la derecha.
2. Elige otro perfil de la lista. LegalDesk lo confirma ("Ahora actúas como Faturista") y vuelve al Inicio con los nuevos permisos.

El cambio queda en el historial y vale también en tus otras pestañas y dispositivos.

## Perfiles que vienen listos

Tu estudio empieza con estos perfiles. Sus nombres están en portugués, como el resto de los datos del estudio; puedes cambiarlos.

| Perfil                                                          | Qué puede hacer                                                                                                                                                                                                                                                                                                                                                                                                           |
| --------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Administrador**                                               | Todo, incluso perfiles, usuarios y configuración, y no está sujeto a las reglas de registro de horas. No se puede modificar ni eliminar.                                                                                                                                                                                                                                                                                  |
| **Sócio revisor** (socio revisor)                               | Registra sus propias horas, ve las horas de todos, cambia el profesional facturado y define si las horas son facturables. Consulta clientes y asuntos.                                                                                                                                                                                                                                                                    |
| **Advogado** (abogado; predeterminado)                          | Registra sus propias horas y consulta clientes y asuntos.                                                                                                                                                                                                                                                                                                                                                                 |
| **Paralegal**                                                   | Registra sus propias horas y consulta clientes y asuntos.                                                                                                                                                                                                                                                                                                                                                                 |
| **Estagiário** (pasante)                                        | Registra sus propias horas y consulta clientes y asuntos.                                                                                                                                                                                                                                                                                                                                                                 |
| **Secretariado** (secretaría)                                   | Registra horas para otros profesionales (por ejemplo, para un socio) y consulta clientes y asuntos.                                                                                                                                                                                                                                                                                                                       |
| **Faturista** (facturación)                                     | Registra y modifica clientes y asuntos, ve y corrige las horas de todos, define si son facturables, cambia el profesional facturado y tiene las excepciones a las reglas de registro de horas. Modifica acuerdos de facturación. Exporta CPF completos de la lista de clientes.                                                                                                                                           |
| **Somente consulta** (solo consulta)                            | Consulta, sin modificar nada.                                                                                                                                                                                                                                                                                                                                                                                             |
| **Administrador de faturamento** (administrador de facturación) | Mantiene los registros de facturación: registra y modifica clientes y asuntos, unifica personas duplicadas, registra tipos de actividad y tipos de honorario, modifica acuerdos de facturación y define si las horas son facturables, gestiona los códigos LEDES y la facturación electrónica LEDES de los clientes; exporta CPF completos. Recibirá los tarifarios cuando lleguen. No registra ni revisa horas de otros. |
| **Administrador financeiro** (administrador financiero)         | Mantendrá los registros financieros (cuentas bancarias, cuentas financieras, formas de pago, cuentas por pagar y por cobrar) cuando lleguen; por ahora solo consulta.                                                                                                                                                                                                                                                     |

Solo **Administrador**, **Sócio revisor**, **Faturista**, **Administrador de faturamento** y **Administrador financeiro** ven, en la lista de asuntos, qué acuerdo de facturación factura cada asunto (permiso **Ver acuerdos de facturación**).

Advogado, Paralegal, Estagiário, Secretariado, Sócio revisor y los administradores de facturación y financiero están **sujetos a las reglas** de registro de horas. Puedes renombrar, modificar o eliminar cualquier perfil, menos Administrador.

## Crear o modificar un perfil

En **Administración › Perfiles**:

1. Haz clic en **Nuevo perfil**, o en **Acciones › Editar perfil** de un perfil existente. **Duplicar** empieza un perfil nuevo con los permisos de otro.
2. Ingresa el **nombre** (único) y, si quieres, una **descripción**.
3. Marca **Perfil predeterminado** si debe valer para quien todavía no tiene perfil. Solo un perfil es el predeterminado.
4. Marca los **permisos**, agrupados en Administración, Registros, Horas y **Excepciones a las reglas de registro de horas**.
5. Haz clic en **Guardar**.

Un perfil que algún usuario tiene no se puede eliminar: quítaselo primero (el menú dice cuántos lo tienen). El **perfil predeterminado** tampoco se puede eliminar ni dejar de ser el predeterminado: para cambiarlo, marca otro perfil como predeterminado. En la lista, el predeterminado muestra también cuántos usuarios sin perfil actúan con él.

**Perfiles que gestionan perfiles.** El Administrador y cualquier perfil con el permiso **Gestionar perfiles y los perfiles de los usuarios** solo los puede crear, modificar, eliminar, dar o quitar quien está **actuando como Administrador**. Así nadie aumenta su propio acceso.

## Excepciones a las reglas de registro de horas

Quien tiene estos permisos no está sujeto a la regla correspondiente. Dáselos a quien corrige registros, como el equipo de facturación:

- **Puede registrar en un asunto cerrado**: registra horas después de la fecha de cierre del asunto.
- **Puede registrar en un período cerrado**: registra horas en un período de corte ya cerrado (vale cuando el período de corte esté configurado).
- **Puede superar el límite diario de la categoría** (vale cuando el límite diario esté configurado).

**Quién registra clientes y asuntos.** Entre los perfiles que vienen listos, solo **Faturista**, **Administrador de faturamento** y el Administrador registran y modifican clientes y asuntos; los demás los consultan. Para cambiarlo, marca **Registrar y modificar clientes** y **Registrar y modificar asuntos** en el perfil.

**Definir si las horas son facturables** también es un permiso aparte, del Administrador, el Administrador de faturamento, el Faturista y el Sócio revisor. Sin él, el registro nuevo queda **facturable** y, al modificar un registro, se mantiene lo guardado; la casilla **Facturable** aparece sin poder cambiarse, con el motivo. Como con el profesional facturado, nadie define si sus **propias** horas son facturables, aunque tenga el permiso. En un período cerrado, cambiar si las horas son facturables requiere un desbloqueo, una ventana de reclasificación o la excepción de período cerrado.

**Pendientes de facturación.** Consultar la lista de [pendientes de facturación](/billing-issues) es del Faturista, el Sócio revisor, el Administrador de faturamento y el Administrador; descartar y reabrir pendientes, del Faturista y el Administrador.

**Cambiar el profesional facturado** es un permiso aparte: con él puedes cambiar solo el profesional facturado de las horas que ves, aunque no puedas registrar horas de ese profesional (por ejemplo, un socio revisor). Nadie cambia el profesional facturado de sus propias horas, aunque lo tenga. El Administrador tiene todos estos permisos.

## Dar perfiles a los usuarios

La pestaña **Usuarios** muestra los usuarios que ya ingresaron a LegalDesk o que recibieron un perfil.

1. Busca por usuario, nombre o correo, o filtra por perfil.
2. En **Acciones › Cambiar perfiles**, marca los perfiles del usuario y haz clic en **Guardar**.
3. Para alguien que no está en la lista, haz clic en **Dar un perfil a un usuario**, ingresa el nombre de usuario con el que ingresa y haz clic en **Continuar**. Si ya tiene perfiles, aparecen marcados para que los cambies.

Si otra persona cambió los perfiles del usuario mientras editabas, LegalDesk te avisa y te pide recargar, en lugar de sobrescribirlos.

Quien ingresa con el rol de administrador del estudio en su cuenta de acceso aparece como **Administrador (cuenta de acceso)**: siempre tiene el perfil Administrador, que no se puede quitar aquí. El último usuario con el perfil Administrador marcado tampoco puede perderlo: dáselo antes a otra persona.

## Historial

La pestaña **Historial** muestra todo cambio de perfiles y de perfiles de usuarios, y todo cambio de perfil activo, con quién lo hizo, cuándo y qué cambió (por ejemplo, "+Puede registrar en un asunto cerrado").
