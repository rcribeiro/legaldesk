# Configurações

Em **Administração › Configurações**, os **administradores do escritório** definem opções que valem para todo o escritório. Cada vez que você salva, o LegalDesk cria uma **nova versão da configuração**, com quem alterou e quando; uma versão anterior pode ser restaurada. Se outra pessoa salvou depois que você abriu a tela, o LegalDesk avisa e pede para recarregar, para que nenhuma alteração seja perdida sem ser vista.

## Lançamento de horas

| Campo                             | O que faz                                                                                                                                                                                                          |
| --------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Unidade de tempo (minutos)**    | O tempo lançado é arredondado para cima em múltiplos deste valor: 10 (padrão), 6, 5, 1 ou outro de 1 a 60. Com 6, `0:07` vira `0:12`. Vale para lançamentos novos e para tempos alterados; os já salvos não mudam. |
| **Cliente de tempo complementar** | O cliente interno do escritório. Somente os casos dele aceitam lançamentos em **datas futuras**, por exemplo férias programadas. Em branco, nenhum caso aceita datas futuras.                                      |
| **Caso de férias**                | O caso do cliente de tempo complementar em que as férias são lançadas. Escolha antes o cliente.                                                                                                                    |

Para buscar o cliente, digite parte do nome, do código ou do CNPJ/CPF e escolha-o na lista; **Remover** deixa o campo em branco. Clique em **Salvar**: a tela confirma com o número da nova versão.

Na migração do LegalDesk 12, estes campos vêm das preferências _UT_QUANT_MINUTOS_, _CLIENTE_TEMPOCOMP_ e _CASO_FERIAS_. **Até a virada, cada pré-carga traz de novo os valores do sistema anterior**: o que for alterado aqui antes disso volta ao valor de lá.

Mudar a unidade de tempo não altera lançamentos já salvos: o tempo de um lançamento só muda quando alguém digita outro tempo. Publicar outras alterações da configuração ou desfazer uma versão também não muda estas configurações, a não ser que se peça explicitamente; cada alteração fica registrada com o valor anterior e o novo. Se um cliente ou caso escolhido aqui deixar de ser válido, a tela mostra um aviso e a configuração fica sem efeito até ser revista.

## Horas decimais

Onde o LegalDesk mostra horas decimais (por exemplo, no total da semana do Timesheet), elas são sempre calculadas a partir do **total em minutos**, com **duas casas decimais**, arredondando a metade para cima: 10 minutos = 0,17 h; 1:30 = 1,50 h. Por isso, a soma de valores já arredondados pode diferir do total em centésimos.
