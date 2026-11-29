# CHECKPOINT

## Teste atual — duas zonas com histórico persistente

- O cenário ativo do servidor foi reduzido às zonas de sangue (`http://localhost:5101`) e remédios (`http://localhost:5103`) em `ServidorCentral/appsettings.json`.
- Cada instância do `SensorSimulado` mantém sua temperatura inicial e, a cada 300 segundos, sorteia uma variação de −1,5 °C a +1,5 °C sobre a leitura anterior. `SENSOR_INTERVALO_SEGUNDOS` permite acelerar somente os testes.
- O servidor continua consultando a cada 60 segundos e grava em `ServidorCentral/leituras.db` somente leituras com horário novo. O banco de usuários permanece separado em `usuarios.db`. `GET /api/historico?periodoMinutos=60` alimenta o gráfico de linhas, enquanto o relatório calcula mínima, média e máxima do banco.
- O gráfico na aba Relatórios mostra uma série por sensor no período selecionado. Também foi configurada uma pasta local de chaves de sessão para evitar falhas de login causadas pelas chaves do perfil Windows neste ambiente.
- Verificação: ambos os projetos compilaram; com intervalo de 1 segundo somente no teste, os dois sensores produziram registros diferentes, o servidor retornou duas séries e dois relatórios, e os registros continuaram disponíveis após reiniciar o servidor. O teste usou um banco isolado em `verificacao-servidor/leituras-teste.db`, sem misturar dados acelerados ao banco normal.
- O cenário normal também foi iniciado e conferido: sangue em 5 °C na porta 5101, remédios em 2 °C na 5103, login administrativo e duas leituras no banco normal. A porta 5200 estava ocupada por outra instância no momento da verificação; a versão nova foi iniciada em `http://localhost:5201`. Encerre a instância antiga da 5200 antes de usar novamente o comando padrão abaixo.

Para iniciar o cenário normal, em três terminais na raiz:

```powershell
$env:SENSOR_ID='sensor-sangue'
$env:SENSOR_AMBIENTE='Área de coleta e armazenamento de sangue'
$env:SENSOR_CATEGORIA='sangue'
$env:SENSOR_TEMPERATURA='5'
dotnet run --project .\SensorSimulado\SensorSimulado.csproj --urls http://localhost:5101
```

```powershell
$env:SENSOR_ID='sensor-remedios'
$env:SENSOR_AMBIENTE='Armazenamento de remédios'
$env:SENSOR_CATEGORIA='remédios'
$env:SENSOR_TEMPERATURA='2'
dotnet run --project .\SensorSimulado\SensorSimulado.csproj --urls http://localhost:5103
```

```powershell
dotnet run --project .\ServidorCentral\ServidorCentral.csproj --urls http://localhost:5200
```

Abra `http://localhost:5200` e entre com o crachá administrativo configurado. Se houver uma instância antiga do servidor em execução, encerre-a antes para carregar esta versão. As notas históricas abaixo descrevem etapas anteriores e podem citar quatro URLs, GPS ou histórico apenas em memória.

## Etapa 3 — atualização mais recente

- Criado no banco SQLite o administrador com crachá `0000001`, usando a senha informada pelo usuário. A senha é armazenada como hash.
- GPS removido. Um IP fictício é associado à sessão: administrativo recebe um endereço em `198.51.100.0/24` que pode mudar a cada login; recepção e laboratório recebem um endereço estável em `192.0.2.0/24`, derivado do crachá. O IP fictício aparece na interface e é registrado na auditoria de alterações.
- Testado com os quatro sensores e servidor em execução: login administrativo, quatro leituras, quatro relatórios, alteração do sensor de vacinas, registro do crachá e IP fictício na auditoria, e aviso ao ultrapassar 3 °C. A média do relatório ficou entre as leituras de 2 °C e 4 °C. Para o teste, o intervalo do servidor foi temporariamente reduzido a 2 segundos.
- A interface ainda não foi verificada visualmente no navegador e os acessos das categorias recepção e laboratório ainda precisam ser exercitados. O roteiro antigo `testes-integracao.ps1` não foi adaptado à autenticação atual.
- As notas históricas abaixo podem conter descrições anteriores substituídas por esta seção. Os sensores ainda aceitam alteração direta sem autenticação, conforme limite já registrado.

## Acesso por crachá

- Implementado cadastro no banco SQLite `ServidorCentral/usuarios.db`, com crachá de 7 dígitos, senha de 5 caracteres armazenada como hash e categoria `recepcao`, `laboratorio` ou `administrativo`.
- Para cadastrar um usuário, na raiz execute `dotnet run --project .\ServidorCentral\ServidorCentral.csproj -- --cadastrar-usuario` e informe os dados no terminal. O cadastro é feito localmente, não pela tela de login.
- O login estabelece sessão por cookie. As APIs do servidor exigem sessão e a alteração de temperatura exige categoria administrativa; a auditoria identifica o crachá autenticado.
- Os projetos compilaram; a validação de crachá inválido no cadastro foi observada. Testes de autenticação, permissões e interface ainda precisam ser concluídos. O antigo `testes-integracao.ps1` usa a API anterior e precisa ser atualizado.
- Os sensores simulados ainda possuem API própria de alteração sem autenticação. É necessário restringir o acesso às portas dos sensores para que o controle de permissões do servidor não seja contornado. Os dados históricos e a auditoria continuam em memória.

## Verificação mais recente

- Os dois projetos compilaram com sucesso, sem erros ou avisos.
- O servidor foi configurado para quatro URLs (portas 5101 a 5104). Corrigido o atributo `hidden` da tela de login, que podia ser sobreposto pelo estilo.
- Foi criado `testes-integracao.ps1` para testar os quatro sensores, autorização, auditoria, relatórios, alertas e indisponibilidade. A execução ficou sem resposta durante a inicialização e foi interrompida; os testes funcionais ainda não foram concluídos. A interface também ainda precisa ser verificada no navegador.
- O login é uma identificação por nome e a autorização é uma confirmação declarada pelo cliente, não uma autenticação ou verificação de permissões. Persistência e autenticação exigem definição do usuário antes de serem consideradas resolvidas.

Para iniciar as duas instâncias adicionais, execute em terminais separados, na raiz do projeto:

```powershell
$env:SENSOR_ID = 'sensor-remedios'
$env:SENSOR_AMBIENTE = 'Armazenamento de remédios'
$env:SENSOR_CATEGORIA = 'remédios'
$env:SENSOR_TEMPERATURA = '9.0'
dotnet run --project .\SensorSimulado\SensorSimulado.csproj --urls http://localhost:5103
```

```powershell
$env:SENSOR_ID = 'sensor-insumos'
$env:SENSOR_AMBIENTE = 'Armazenamento de insumos para criação'
$env:SENSOR_CATEGORIA = 'insumos'
$env:SENSOR_TEMPERATURA = '2.0'
dotnet run --project .\SensorSimulado\SensorSimulado.csproj --urls http://localhost:5104
```

## Atualização pós-etapas 1, 2 e 3

### Alterações realizadas

- A interface foi reorganizada para o fluxo `login -> painel`, com três abas: **Relatórios**, **Avisos** e **Controle de temperatura**.
- Relatórios usam `GET /api/relatorios?periodoMinutos={minutos}` e mostram, por sensor, amostras, mínima, média, máxima e última leitura. O período é escolhido pelo usuário (15 min, 1 h, 6 h ou 24 h).
- O servidor guarda em memória até 10.000 leituras históricas para produzir as médias. Esse histórico, assim como usuários e auditoria, é perdido ao reiniciar.
- A aba de avisos reúne alertas de variação e alertas automáticos de temperatura acima do limite da zona.
- O controle de temperatura foi separado em uma aba própria. A solicitação exige usuário identificado, caixa de autorização e confirmação no navegador; a auditoria registra que a alteração foi autorizada.
- O verificador automático usa `ControleAutomatico:LimitesPorZona` em `ServidorCentral/appsettings.json`, associando o limite ao nome do ambiente/zona enviado pelo sensor.
- `dotnet build .\ServidorCentral\ServidorCentral.csproj` foi executado com sucesso, sem avisos ou erros.

### Limites das quatro zonas configurados

- Área de coleta e armazenamento de sangue: máximo de 7 °C.
- Armazenamento de vacinas: máximo de 3 °C.
- Armazenamento de insumos para criação: máximo de 3 °C.
- Armazenamento de remédios: máximo de 10 °C.
- O alerta é registrado uma vez enquanto a condição permanecer ativa e pode ser consultado em `GET /api/alertas`.

## Objetivo

Protótipo de sistema distribuído para monitoramento de temperatura em ambientes laboratoriais. O escopo está em `contexto.txt`; a conversa de referência definiu APIs independentes em C#, HTTP/JSON e início com dois sensores. Temperaturas são fictícias, para demonstração, e não recomendações de armazenamento.

## Etapa 1 — sensores simulados

### Realizado

- Projeto ASP.NET Core `SensorSimulado` com `GET /api/sensor` para retornar identificador, ambiente, categoria, temperatura em Celsius e horário.
- `PUT /api/sensor/temperatura` altera a temperatura fictícia. Identificador, ambiente, categoria e temperatura inicial vêm de variáveis de ambiente.
- É possível iniciar processos independentes para as categorias sangue, vacinas, remédios e insumos de criação.
- Comandos de exemplo para duas instâncias estão abaixo.

```powershell
# Terminal 1, na pasta SensorSimulado
$env:SENSOR_ID = "sensor-sangue"
$env:SENSOR_AMBIENTE = "Área de coleta e armazenamento de sangue"
$env:SENSOR_CATEGORIA = "sangue"
$env:SENSOR_TEMPERATURA = "5.0"
dotnet run --project .\SensorSimulado.csproj --urls http://localhost:5101

# Terminal 2, na pasta SensorSimulado
$env:SENSOR_ID = "sensor-vacinas"
$env:SENSOR_AMBIENTE = "Armazenamento de vacinas"
$env:SENSOR_CATEGORIA = "vacinas"
$env:SENSOR_TEMPERATURA = "6.0"
dotnet run --project .\SensorSimulado.csproj --urls http://localhost:5102
```

### Pendências da etapa 1

- Iniciar as instâncias e conferir as rotas HTTP.
- Criar comandos de exemplo para remédios e insumos de criação.

## Etapa atual: 2 — servidor central C# (implementação inicial)

### Realizado

- Criado o projeto ASP.NET Core `ServidorCentral`.
- Worker consulta as URLs configuradas em `ServidorCentral/appsettings.json` a cada 1 minuto, mantém as leituras mais recentes e marca como indisponível um sensor que falha após já ter respondido.
- `GET /api/sensores` retorna leituras recentes. Uma variação absoluta de pelo menos 3 °C entre leituras consecutivas conta como evento; `GET /api/alertas` registra um alerta quando ocorrem mais de três eventos para o mesmo sensor em uma janela móvel de 5 minutos. O alerta dispara ao cruzar o limite e não se repete enquanto a condição permanecer ativa.
- `PUT /api/sensores/{sensorId}/temperatura` encaminha a alteração ao sensor e exige `usuario` e `temperatura` no JSON. O servidor registra usuário, horário, sensor, ambiente, IP de origem e valor alterado.
- Configuração solicitada: variação mínima 3,0 °C, mais de 3 variações, janela de 5 minutos e consulta a cada 60 segundos. Esses parâmetros implementam a regra indicada pelo usuário; não são limites de conservação.

### Rotas do servidor

- `GET http://localhost:5200/api/sensores`
- `GET http://localhost:5200/api/alertas`
- `GET http://localhost:5200/api/auditoria`
- `PUT http://localhost:5200/api/sensores/sensor-sangue/temperatura`, JSON: `{"usuario":"operador-demo","temperatura":7.1}`

Inicie o servidor em um terminal, na pasta raiz: `dotnet run --project .\ServidorCentral\ServidorCentral.csproj --urls http://localhost:5200`.

### Pendências da etapa 2

- Iniciar sensores e servidor juntos e conferir chamadas, alertas, registro de auditoria e indisponibilidade.
- Avaliar se alertas repetidos em cada consulta devem ser agrupados antes da etapa 3.
- A auditoria e os alertas são mantidos somente em memória e se perdem ao reiniciar o servidor.
- A auditoria recebe o usuário informado pela API; autenticação/cadastro e identificação mais confiável do usuário ficam para a etapa 3.
- A localização registrada nesta etapa é o IP observado pelo servidor, não a geolocalização física da máquina.

## Etapa atual: 3 — interface visual (implementação inicial)

### Realizado

- Interface web responsiva servida pelo próprio `ServidorCentral`, em `ServidorCentral/wwwroot`.
- Cadastro simples de nome de usuário por `POST /api/usuarios`; o servidor guarda nomes em memória e os lista em `GET /api/usuarios`.
- Painel atualiza leituras, estados online/indisponível, alertas e alterações registradas uma vez por minuto.
- Controle remoto encaminha a temperatura selecionada e identifica o usuário cadastrado.
- Antes de enviar uma alteração, o navegador tenta obter latitude/longitude via Geolocation API. A permissão pode ser negada; nesse caso, essa indisponibilidade fica registrada junto ao IP de origem observado pelo servidor.
- Auditoria inclui usuário, horário, sensor, ambiente, IP, localização informada pelo navegador e temperatura aplicada.

### Pendências da etapa 3

- Abrir o painel e verificar os fluxos com sensores e servidor em execução.
- O cadastro é apenas um nome, não autenticação por senha; usuários e auditoria são voláteis e se perdem quando o servidor reinicia.
- A localização GPS depende da permissão do navegador e de contexto seguro (localhost/HTTPS). Se negada, o protótipo registra a indisponibilidade e o IP, sem inferir localização física.

## Limites do protótipo

- Serviços e APIs ainda não foram executados nem verificados.
- Sem persistência, autenticação ou garantia de alta disponibilidade.
- Valores e limites configurados são apenas para demonstração.
