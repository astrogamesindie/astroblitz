# Documentação técnica — Astro Crawler

> Este arquivo não existia no repositório quando foi exigido pelo `AGENTS.md`;
> foi criado em 26/11/2026 junto com o Modo Esquadrão. Por enquanto ele cobre
> apenas os modos de jogo; as demais áreas do projeto ainda precisam ser
> documentadas aqui.

## Modos de jogo

O modo selecionado fica em `RunController.mode` (`RunMode` em
`Assets/AstroCrawler/Scripts/Data/AstroEnums.cs`):

| Modo | `RunMode` | Nave | Ondas | Pontuação |
|---|---|---|---|---|
| Campanha | `Campaign` | a escolhida no hangar | 10 por nível, chefe na 10ª | — |
| Modo Infinito | `Endless` | a escolhida no hangar | infinitas (ciclos de 5) | recorde local + ranking (Play Games / Game Center) |
| Modo Esquadrão | `Squadron` | sempre a padrão (`ShipUnlocks.FreeShipId` = `vanguard`) | infinitas (mesmas do Infinito) | recorde local próprio, sem ranking |

Propriedades auxiliares do `RunController`:

- `isEndless`: apenas o Modo Infinito (ranking, ícone ∞).
- `isSquadron`: apenas o Modo Esquadrão.
- `isInfinite`: Infinito **ou** Esquadrão. Usado em tudo que depende de "as
  ondas não acabam": gerador de ondas (`StageCatalog.GetEndlessWave`), escala
  de vida, escala de XP (`EndlessXpScale`), limite de nível 12, pontuação por
  onda/abate, créditos pagos a cada onda, ausência de reviver e de vitória, e
  a UI (HUD, pausa, tela de fim, warp, menu).

O modo não é salvo entre sessões (igual ao comportamento anterior do Infinito).

## Modo Esquadrão

### Regras implementadas

- A run usa sempre a nave padrão (Vanguarda-7), independentemente da nave
  selecionada no hangar. `RunController.BeginRun` troca a definição, e
  `GameUI.StartSelectedShip` já passa a nave padrão para o warp.
- O modo está sempre liberado (não depende de concluir níveis).
- O nível 1 continua dando uma melhoria normal.
- A cada `RunController.SquadronPickEvery` (= 3) níveis, enquanto houver
  posição livre, a escolha do nível vira **nave aliada**. Com 3 posições, isso
  acontece nos níveis 3, 6 e 9; o nível 12 volta a dar melhoria normal.
  1. escolher uma de até 3 naves oferecidas, sorteadas entre as naves
     elegíveis (`RunController.IsWingmanEligible`) sem repetir as que já estão
     na ala. Se todas as elegíveis já estiverem, repetições são permitidas.
     **A nave pilotada (`ship.definition`, hoje a Vanguarda-7) nunca é
     oferecida como aliada dela mesma**, nem no caso de repetição.
     **As naves de Natal (`noel`, `arvore`, `neve`) nunca são oferecidas**,
     porque ainda não estão prontas. A regra usa
     `ShipUnlocks.IsAvailableForAcquisition`, a mesma que as tira da loja.
     Hoje são elegíveis `vanguard`, `bastion`, `spectre`, `aurora` e `orion`;
  2. escolher uma das **3 posições em triângulo** livres ao redor da nave
     principal (0 = em cima, 1 = embaixo à esquerda, 2 = embaixo à direita).
- Com as 3 posições ocupadas, as escolhas voltam a ser só melhorias.
- Cada aliada traz a **habilidade especial** da sua nave: um botão a mais na
  fileira do canto inferior direito, à esquerda do botão da nave principal
  (até 4 habilidades no total). Ver "Habilidades das aliadas".
- Cada aliada traz também as **cartas exclusivas** da sua nave para o
  sorteio de melhorias (ver "Cartas das aliadas").
- As naves oferecidas não dependem de o jogador possuí-las no hangar.
- A pontuação usa as mesmas regras do Infinito (`EndlessScore`), mas o recorde
  fica em `PlayerPrefs` na chave `AstroCrawler.Squadron.v1.best`
  (`RunController.SquadronBest`) e **não** é enviado ao ranking. Runs em
  `DebugMode` não registram recorde.

### Naves aliadas (`Combat/SquadronWing.cs`)

- Criado pelo `RunController.BeginRun` no modo Esquadrão e destruído no
  `TearDown`. Fica como filho direto do `CombatWorld`, **não** em
  `CombatWorld.effectRoot` (pasta `AbilityObjects`), porque `CombatWorld.ClearAll`
  esvazia essa pasta depois de cada chefe.
- Cada aliada fica parada num vértice de um triângulo equilátero centrado na
  nave: a 1,5 unidade dela (`SquadronWing.SlotRadius`), nos ângulos 90°, 210°
  e 330° (`SlotOffset`). Não recebe dano e não colide.
- Dispara sozinha no inimigo mais próximo dentro do alcance
  (`CombatWorld.NearestInRange`, a partir da própria posição), com:
  - dano = `damagePerShot` da nave × `DamageShare` (0,55) × multiplicador de
    dano da run; bônus contra chefe e chance de crítico (×2) das cartas;
  - intervalo = `fireInterval` da nave × `FireIntervalScale` (1,25) ×
    `fireIntervalScale` da run;
  - `baseProjectiles` da nave em faixas paralelas; perfuração se a run tiver.
- Não herda melhorias passivas do hangar nem os especiais/assinaturas da nave.

### Habilidades das aliadas (`Combat/PlayerShip.Special.cs`, `UI/ShipAbilityButton.cs`)

- A habilidade roda na nave principal (as aliadas só atiram). `PlayerShip`
  guarda uma lista `WingSpecial` (dona, definição, recarga, tempo ativo e VFX
  próprio), preenchida por `AddWingSpecial` quando a aliada é posicionada.
  Naves sem especial (`ShipSpecialKind.None`) não ganham botão.
- A aliada entra com a habilidade já carregada. A recarga de cada uma é
  independente e corre só durante a onda (`TickSpecial`).
- `SpecialIs(kind)` considera a habilidade própria **e** as emprestadas: assim
  Sobrecarga (cadência), Amplificar (dano), Égide (proteção), Estase
  (congelamento) e Reparo (cura) funcionam vindo de qualquer aliada. Com duas
  do mesmo tipo ativas, vale a mais forte.
- Cartas que mexem no especial também valem para as emprestadas: redução de
  recarga, duração extra, Paradoxo (`ReduceSpecialCooldown`) e Sobrecarga
  Furiosa (`ExtendSpecial`). `EffectRunner.OnSpecialActivated` é chamado a
  cada ativação. A assinatura visual (`OnSignatureSpecial`) segue só a
  habilidade da nave principal.
- UI: `GameUI.Special` instancia o mesmo prefab `ShipAbilityButton` mais 3
  vezes (`WingAbility0..2`, um por posição, `SquadronWing.SlotCount`), com `Bind(run, índice)`. Cada botão fica 172 px à
  esquerda do anterior, em escala 0,8, na cor da nave dona, e permanece oculto
  até a aliada correspondente entrar. O clique chama
  `RunController.ActivateWingSpecial(i)`, com as mesmas travas da habilidade
  principal (onda em andamento, jogo sem pausa, sem anúncio ou bloqueio de
  atualização).

### Cartas das aliadas (`Cards/CardSystem.cs`)

- `CardSystem.AddShipCards` adiciona ao pool da run as cartas exclusivas do
  deck da nave aliada que ainda não estão nele. É chamado por
  `RunController.ConfirmWingman`.
- O desbloqueio segue a regra normal (`CardUnlocks.IsUnlocked`) usando o nível
  de upgrade **da nave aliada**. Com essa nave sem upgrades, entram as 3
  cartas de `unlockLevel` 0. As de nível 10/30/60 exigem ter evoluído essa
  nave no hangar.

### Fluxo de escolha (`Game/RunController.cs`)

- `PrepareNextPick()` decide entre escolha de aliada (`isWingmanPick`, ofertas
  em `WingmanOffers`) e cartas normais. É usado pelo `OpenLevelPick` e pela
  sequência de escolhas pendentes.
- `ConfirmWingman(ship, slot)` posiciona a aliada e retoma a luta pelo mesmo
  caminho das melhorias (`ResumeAfterPick`). `ConfirmUpgrade` é recusado
  enquanto `isWingmanPick` estiver ativo.
- `claimingLevel` informa o nível que a escolha em tela está pagando.

### Interface

- `UI/GameUI.Squadron.cs`: tela `WingmanScreen`, construída em tempo de
  execução na mesma camada da `EvolutionScreen`. Passo 1: cartões das naves
  (casco, nome, dano, tiros/s, DPS). Passo 2: a nave principal no centro e
  as 3 posições em triângulo (uma acima, duas abaixo dos lados), como na
  arena; posições ocupadas aparecem com a nave e desativadas;
  botão "TROCAR NAVE" volta ao passo 1. `GameUI.HandlePhaseChanged` mostra
  essa tela em vez da de melhorias quando `run.isWingmanPick`.
- `UI/GameUI.Modes.cs`: terceiro cartão "MODO ESQUADRÃO" na página de modos
  (retrato: três cartões empilhados de 540 px e o título no topo da página;
  paisagem: três cartões de 580 px lado a lado). O cartão não tem botão
  secundário; JOGAR ocupa a largura. A linha de modo do menu e o ícone
  (`ic_esquadrao`, com o sprite `ship` como alternativa) também tratam o modo.

## Ícones das cartas

- O ícone de cada carta é pintado com a **cor exata da carta**, a mesma do
  anel, da régua e dos marcadores de nível (`CardWidget.Bind`): Fósforo no
  nível 1, Ciano no 2, Magenta no 3; nas pré-visualizações, a cor da
  categoria. Antes era usada uma versão clareada (35% da cor + 65% de branco).
- O tingimento da UI multiplica a cor pela arte, então a arte precisa ser
  branca. `CardIconFactory.Get` passa toda arte importada por `Monochrome`:
  se a arte for colorida (saturação média acima de 0,08), gera uma cópia em
  tons de branco que mantém o alfa e o sombreado interno. A leitura dos pixels
  passa por uma RenderTexture, então a textura não precisa de Read/Write. Arte
  branca é usada como está. Hoje só `ShieldIcon.png` (carta Defesa) é colorida
  (bege, média #C3AE90); as demais 19 artes de carta e os glifos
  procedurais já são brancos.
- **Espessura padrão:** todo traço de ícone de carta tem **4,7% da largura do
  ícone** (`CardIconFactory.Stroke` = 0,047 de meia-largura no espaço -1..1 dos
  glifos). Esse é o valor mediano das artes de linha `ic_*`, o estilo
  dominante.
  - **Artes de carta:** estão em `Resources/AstroCrawler/Art/CardIcons/card_<original>.png`
    (128 px no maior lado, brancas, com antialiasing) e são carregadas por
    `ArtLibrary.EffectIcon` via `CardArt`. As artes de linha foram redesenhadas
    a partir da linha central do traço original. As artes preenchidas (coração
    `PictoIcon_Life`, ímã `PictoIcon_Magnet`, caveira `PictoIcon_EnemyLevel`,
    raio `PictoIcon_Energy` e escudo `ShieldIcon`) viraram contorno da própria
    silhueta.
  - **Originais preservados:** os arquivos originais continuam onde estavam,
    porque também servem ao resto da UI (botões de habilidade, ícone do Modo
    Infinito, menus). Se uma arte de carta faltar, `CardArt` usa a original.
  - **Glifos desenhados por código:** são gerados em 128 px com 3×3 amostras
    por pixel (antialiasing). Todos os traços usam a mesma espessura `t`; os
    multiplicadores antigos (0,5× a 1,4×) foram removidos. Cruzes e barras que
    eram retângulos preenchidos viraram traços (`Plus`, `OutArrow`), e `Box`
    passou a centralizar o traço na borda, como `Line` e `Ring`. Pontos
    preenchidos (discos) seguem como detalhes.
  - **Centralização:** os offsets de `CardIconFactory.CenterArtwork` foram
    medidos de novo nas artes de carta (centro ponderado pelo alfa > 16/255,
    em pixels de textura).
  - **Ferramentas:** os scripts de reprocessamento e da folha de contato foram
    rodados fora do projeto (Python com Pillow, SciPy e scikit-image) e não
    fazem parte do repositório. As folhas de antes e depois estão na raiz:
    `icones_cartas_antes.png` e `icones_cartas_traco_uniforme.png`.
- O HUD (ícones das melhorias adquiridas) já usava a cor direta e passa a
  receber a arte branca. A silhueta preta da "próxima carta exclusiva" e das
  cartas misteriosas continua preta.

## Menu principal (retrato)

- O grupo da nave no menu (brilho, anel, nave, base, botão de troca, nome e
  chip "NÍVEL") fica dentro de `HeroZone/HeroContent`. O componente
  `UI/HeroFit.cs`, na `HeroZone`, reduz a escala do `HeroContent` (nunca
  aumenta) quando a altura livre entre o logo e o bloco de ações é menor que a
  do grupo. A escala gira em torno do centro visual do grupo, e na escala 1 as
  posições são as mesmas de antes.

## Hangar: carrossel de naves (`UI/GameUI.Hangar.cs`, `UI/CarouselSnap.cs`)

- **Folga nas pontas** (`LayoutShipCarousel`): em tempo de execução, a largura
  do conteúdo passa a ser a do viewport mais `(naves − 1) × 580`
  (`ShipCarouselStep`). Assim cada card, inclusive o primeiro e o último, pode
  parar no centro da tela. O `CarouselSnap` recebe o novo centro do primeiro
  card por `SetFirstCentre`. Vale para retrato e paisagem e roda no `Bind`, ao
  abrir a tela e quando o banner muda a altura (`FitHangarCard`).
- **Toque num card:** `SelectShip` desliza o card tocado para o centro antes
  de selecioná-lo (ou de tentar comprá-lo, se estiver bloqueado).
- **Altura em paisagem** (`FitHangarCardLandscape`): os cards encolhem, sem
  nunca crescer, para que o card escolhido (desenhado 1,03× maior,
  `HangarSelectedScale`) e o selo "SELECIONADA/BLOQUEADA" acima dele caibam na
  altura do carrossel, com 30 unidades de margem. A escala de repouso fica em
  `hangarCardScale`, e a animação de seleção em `RefreshSelectedShip` a
  respeita.
- **Retrato** (`FitHangarCard`): o card cresce com a tela (entre 1,25× e
  1,7×) e fica **centralizado** no espaço entre o título e o banner, contando o
  selo acima dele. As setas ficam na **altura do centro do card**. Antes, o card
  descia 35% da sobra de altura e as setas ficavam na metade de baixo dele.

## HUD da run em retrato (`UI/GameUI.Hud.cs`)

- **Linha de cima:** o painel de vida/XP fica à esquerda, com 420 de largura
  (`HullPanelWidth`; em paisagem continua com 600). A bandeja de melhorias
  fica ao lado dele, até a coluna de pausa e velocidade, e cresce para baixo.
  Antes, a bandeja ficava no canto inferior esquerdo.
- **Nível da nave:** um selo hexagonal com o número (`LevelBadge`, cujo texto é
  o `xpLabel`), à esquerda da barra de XP. No nível máximo, o número fica
  dourado.
- **Barra de XP:** sem texto dentro; antes mostrava "NAVE NV 10 · 4 / 163 XP".
  Vale nas duas orientações.
- **Trilha de ondas:** continua na linha y = −204 e só desce quando a bandeja
  de melhorias passa dessa altura (`PositionWaveRow`). O placar "PONTOS"
  acompanha a trilha, 112 abaixo dela.
- O HUD é "assado" na cena. `GameUI.LayoutVersion` passou para 36, então uma
  cena assada antes é reconstruída em tempo de execução até ser assada de
  novo (Tools > AstroCrawler > Reassar interface).

## Página de modos em retrato (`UI/GameUI.Modes.cs`)

- `FitModesCards` empilha os 3 cards abaixo do botão voltar e do título
  (reserva de 200 no topo) e os reduz se a página for baixa demais, por causa
  do banner. É chamado ao atualizar a página e quando o banner muda a
  altura. A escala de repouso fica em `modesCardScale`, que a animação de
  seleção e o `ButtonFeedback` respeitam.
- As linhas de status não mostram mais o nome da nave: a Campanha mostra
  "0 / 10 NÍVEIS CONCLUÍDOS", e o Infinito e o Esquadrão mostram só
  "RECORDE …".

## Troca (refresh) de cartas na escolha de melhoria

Regras de design:

- **Por carta:** cada carta da escolha de melhoria tem um botão "TROCAR"
  embaixo dela. Ele troca só aquela carta, e as outras ficam.
- **Custo:** a primeira troca de cada tela de escolha é **grátis**
  (`RunController.FreeCardRefreshesPerPick` = 1). Cada troca seguinte custa
  **um anúncio premiado**. O contador zera a cada nova escolha (cada nível
  ganho).
- **Premium (anúncios removidos):** troca sem vídeo e sem limite, como as
  outras recompensas em vídeo (`PremiumRewards`).
- **Sorteio:** a carta nova sai do pool da run, nunca já no nível máximo e
  nunca igual a uma carta que está na tela (incluindo a que saiu). Se não
  houver outra carta possível, o botão some.
- **Fora da troca:** a escolha de nave aliada do Esquadrão.
- **Sem anúncio carregado:** o botão mostra "SEM VÍDEO", e um toque pede um
  novo anúncio (`AndroidAds.RetryLoading`). Enquanto um vídeo toca, os botões
  ficam desativados.
- **Segurança:** a recompensa do anúncio só troca a carta se a tela ainda for
  a mesma escolha e a carta paga ainda estiver no mesmo lugar.

Implementação:

- `Cards/CardSystem.cs`: `RefreshesThisPick` (zera em `PrepareChoices`),
  `CanRefresh(index)` e `RefreshChoice(index)`.
- `Game/RunController.cs`: `FreeCardRefreshLeft`, `CanRefreshChoice(index)`
  (só em `UpgradeSelection` e fora da escolha de aliada) e
  `RefreshChoice(index)`.
- `UI/CardWidget.cs`: botão `Refresh`, criado na hora (`EnsureRefreshButton`),
  com `SetRefreshState` e o evento `onRefreshRequested`.
- `UI/GameUI.Run.cs`: `HandleEvolutionRefresh` decide entre grátis, premium e
  anúncio; `ApplyEvolutionRefresh` troca a carta e a anima;
  `RefreshEvolutionRefreshButtons` define o rótulo de cada botão: "TROCAR ·
  GRÁTIS" (verde), "▶ TROCAR" (anúncio), "TROCAR" (premium) ou "SEM VÍDEO". O
  layout reserva a faixa do botão abaixo das cartas.
- `UI/GameUI.Ads.cs`: `RefreshAdControls` atualiza os botões quando um
  anúncio carrega ou termina.
- `GameUI.LayoutVersion` passou para 37.

## FTUE (primeira experiência do jogador)

Segue a proposta "Astro Blitz — Proposta de FTUE e retenção D1/D3/D7" (fases 1
e 2), **mantendo o calendário de boas-vindas de 5 dias**.

### Quem vê

- `FtueState.EnsureInitialized` (chamado no `Bind`): quem tem qualquer
  progresso (um nível vencido, um atributo comprado ou uma recompensa de
  boas-vindas resgatada) é veterano e não vê a FTUE. Os demais começam com
  `TutorialDoneKey` = 0 e `MenuStepKey` = 0.
- `TutorialDoneKey` e `MenuStepKey` vão no `ProgressSnapshot`, ou seja, para
  a nuvem. As lições concluídas (`LessonsKey`), o dia de instalação e o
  contador de resultados ficam só no aparelho.
- O "ZERAR ATRIBUTOS" do editor apaga as chaves e faz a FTUE começar de novo,
  com as lições zeradas.

### Partida tutorial (`RunController.isTutorialRun`, `UI/GameUI.Ftue.cs`)

- Ao abrir o app, quem tem a FTUE pendente entra direto no Nível 1 da Campanha
  com a Vanguarda-7 (`TickFtueAutoStart`, uma vez por abertura). Se perder,
  volta ao menu, e o JOGAR no Nível 1 com a Vanguarda-7 refaz a partida
  tutorial.
- Diferenças da partida tutorial:
  - não há escolha de nível 1: a primeira escolha vem no nível 2;
  - dano recebido a 60% (`PlayerShip.IncomingDamageScale`);
  - chefe com 60% da vida (`CombatWorld.bossHealthScale`).
- **Lições** (camada de destaque: anel pulsando, seta e uma frase; não
  bloqueia toques):
  1. Onda 1, início: "Sua nave atira sozinha. Sobreviva!" por 3,5 s.
  2. Onda 1, a partir de 8 s com inimigos na tela e a habilidade pronta: o
     jogo cai para 10% da velocidade e aponta o botão de habilidade até o
     toque. Pausa, velocidade e "PULAR TUTORIAL" ficam escondidos até aqui.
  3. 1ª escolha: cartas fixas (Tiros Extras, Cadência Aumentada, Escudo
     Recarregável), sem botão TROCAR, com a dica "Subiu de nível! Escolha uma
     melhoria."
  4. 2ª escolha: Cura por Abate, Tiros Perfurantes e Mísseis. O TROCAR da Cura
     por Abate é apontado, e a troca traz a primeira possível entre Buraco
     Negro, Chance Crítica e Sobrecarga Mais Rápida.
  5. Onda 6: aviso "EMBOSCADA!". Após 2 s, entram 10 interceptores e o dano
     recebido vai a 8×; após mais 6 s, a derrota é forçada. A tela de derrota
     mostra só "REVIVER · GRÁTIS", que revive sem anúncio, limpa os inimigos
     (`CombatWorld.RemoveEnemy`) e volta o dano a 60%. Não acontece se o
     reviver da partida já foi usado.
  6. Chefe (onda 10): com a habilidade pronta, câmera lenta por até 4 s
     apontando a habilidade.
- Vencer marca a FTUE como concluída (`FtueState.MarkTutorialDone`).
  "PULAR TUTORIAL" também conclui e volta ao menu, com o Nível 1 ainda por
  vencer.

### Telas do menu, em ordem (`FtueState.MenuStep`)

| Passo | Alvo | Frase | Conclui quando |
| --- | --- | --- | --- |
| Upgrades | bloco UPGRADES | "Fique mais forte para sempre: melhore sua nave." | a tela abre |
| Welcome | — | (o calendário de boas-vindas abre sozinho) | o dia é resgatado |
| BaseDeck | bloco DECK BASE | "Sua carta nova já está no deck base." | a tela abre |
| Play | JOGAR | "Próximo: Nível 2. Vamos lá!" | o JOGAR é tocado |
| AfterLevel2 | — | — | a Vanguarda-7 vence o Nível 2 |
| Ships | bloco NAVES | "No 5º dia de login você ganha créditos para uma nave nova." | a tela abre |
| Daily | presente diário (a partir do D1) | "Seu presente diário chegou." | o presente abre |
| Squadron | botão de modo (a partir do D1) | "Novo modo: monte sua esquadrilha." | a página de modos abre |

### O que fica segurado

- **Calendário de boas-vindas:** depois da tela de upgrades
  (`FtueState.WelcomeAllowed`).
- **Login ("Salve seu progresso") e oferta inicial:** depois de vencer o
  Nível 2 (`FtueState.AfterLevel2`). O relógio de 24 h da oferta só começa a
  partir daí (`StarterPack.OfferAllowed`).
- **Notas da versão:** não abrem sozinhas enquanto a FTUE está pendente.
- **Intersticial depois do resultado:** nunca no dia da instalação; nos dias
  seguintes, só a partir do 3º resultado do dia
  (`FtueState.CountResultAndAllowInterstitial`).
- **Cartão "Amanhã":** ao voltar ao menu depois de uma partida, com o dia já
  resgatado e o calendário não terminado, aparece por 5 s, por exemplo
  "Amanhã: 500 créditos. Libera em 05:12."

### Fora desta etapa (fase 3 da proposta e itens sem suporte no projeto)

- Missões diárias, baú de 3 dias, barra de progresso da nave nova, segunda
  chance da oferta inicial e recompensa do ranking semanal: sistemas novos.
- Notificações push: o projeto não tem o pacote de notificações.
- Eventos de analytics `ftue_*`: o projeto não tem Firebase Analytics.
- Bônus de 200 créditos pelo login: o login baixa o progresso da nuvem, que
  pode sobrescrever os créditos locais; precisa de desenho próprio.

## Áudio (`Audio/SoundDirector.cs`, `Data/SoundLibrary.cs`, `Editor/AstroCrawlerSoundBuilder.cs`)

- Cada momento sonoro é um valor do enum `Sound`. Valores novos entram **no
  fim** do enum: o `SoundLibrary.asset` guarda o número, e inserir no meio
  troca os sons de todos os cues salvos.
- A mixagem (clipe, camada, volume, cooldown, variação e tom base) fica na
  tabela de `AstroCrawlerSoundBuilder`. O menu **Tools > AstroCrawler >
  Gerar SoundLibrary** reescreve o asset a partir dela; ajustes feitos só no
  inspector se perdem na próxima geração.
- `Cue.pitch` é o tom base do clipe (1 = como foi gravado).
- **Direção (08/12/2026):** fora do combate (menu, hangar, lojas,
  recompensas, pausa, contagem de créditos) a linguagem é "cozy"; o combate
  mantém a linguagem própria, mais dura.
- API de chamada (`Sfx`):
  - `Play(sound)`: como gravado, com a variação aleatória do cue;
  - `PlayStep(sound, passo, atraso)`: afinado num passo da escala
    pentatônica maior (0 = como gravado, 3 = quinta, 5 = oitava), sem
    variação aleatória; o atraso usa tempo real (funciona com o jogo pausado);
  - `PlayStreak(sound)`: repetições com menos de 1,2 s entre si sobem um
    passo, até o passo 4; uma pausa volta ao passo 0. A variante
    `PlayStreak(sound, janela, topo, porPasso)` deixa a chamada escolher a
    janela, o passo máximo e quantas repetições valem um passo. Uma
    repetição barrada pelo cooldown não conta;
  - `PlayAtPitch(sound, tom)`: tom livre (1 = como gravado), para sons que
    acompanham um valor contínuo e não uma escala;
  - `PlayReward()`: gesto de "receber" — `Sound.Reward` e, 0,13 s depois, o
    mesmo som uma quinta acima. Gastar é uma nota (`Purchase`); receber são
    duas.
- Onde cada recurso é usado fora do combate:

  | Momento | Som |
  |---|---|
  | Compra de melhoria no hangar | `PlayStreak(Purchase)` |
  | Comprar nave ou carta do deck base com créditos | `Purchase` |
  | Prêmio diário, calendário, vídeo de créditos, notas de versão, Starter Pack, nave comprada na loja | `PlayReward()` |
  | Revelação de carta (hangar, deck base, calendário) | 3 batidas `Select` (kalimba) nos passos 0, 2 e 3; a virada é `CardRevealed` |
  | Moedas chegando ao contador (`CoinBurst`) | `CoinLanded` (`Click_Scoop_Up`, o antigo clique de `Select`) subindo do passo 0 ao 4 conforme a contagem; a última moeda toca `Reward`. Mantido a pedido do usuário |
  | Internet de volta (`ConnectivityGuard`) | `Confirm` (neutro, não é recompensa) |
  | Negado | `Cozy_Denied`: duas notas graves de madeira descendo (antes `Glitch_16`) |

- **Botões (`Tap`, `Back`, `Navigate`, `Toggle`, `Select`, `Denied`) e
  iniciar fase (`Play`):** sons sintetizados por `Tools/audio/synth_cozy_ui.py`
  em `Assets/AstroCrawler/Audio/UI/Cozy/`, todos em notas da pentatônica de
  Sol maior, o tom da música do menu (estimado por croma: Sol 44 %, Si 18 %,
  Ré 10 %). Madeira nos toques do dia a dia; kalimba em `Select` (Sol
  agudo, G5) e `Play` (arpejo Sol–Si–Ré–Sol sobre um acorde suave). Os arquivos
  são ~12 dB mais altos que os cliques antigos, por isso os volumes baixos
  na tabela. Importação própria: PCM, `DecompressOnLoad` (ADPCM chia sob
  tons puros). Para mudar um som, editar o script, rodar
  `python Tools/audio/synth_cozy_ui.py <pasta de prévias> Assets/AstroCrawler/Audio/UI/Cozy`
  e regerar a SoundLibrary.
- A música do menu foi mantida (decisão do usuário, 08/12/2026).
- A escolha de cartas durante a run continua com `UpgradeChosen`.
- `Cue.keepTail`: o som protege a própria cauda (até 3,5 s). O rodízio das
  12 vozes pula as vozes protegidas; se todas estiverem protegidas, corta a
  mais antiga mesmo assim. Ligado em `BossIncoming`, `BossDown`, `Victory`,
  `Defeat` e `LevelUp`.
- **Combate (direção "satisfatório com impacto"):** glitch só para o que
  machuca ou ameaça a nave. O canhão continua **sem som de propósito**: atira
  a run inteira e seria o primeiro som a cansar.

  | Momento | Som |
  |---|---|
  | Abate (`CombatWorld`) | `Tone1A_Double` (antes `Glitch_13`) via `PlayStreak(EnemyDown, 0,8 s, topo 5, 3 abates por passo)`: sobe um passo a cada 3 abates seguidos, até a oitava; 0,8 s sem abate volta ao início |
  | Orbe de XP coletado (`RunController.AddXp`) | `XpPickup` (`High_Click_1`, volume 0,12) com tom de 0,9 a 1,5 conforme a barra de XP |
  | Subida de nível (`RunController.AddXp`) | `LevelUp`: `Tone1A_OctaveUp` uma quinta acima com camada `Reverse_Ring_2`, no lugar do tique de XP |
  | Nave atingida | `Glitch_13` (antes `Glitch_5`, o clipe mais áspero) |
  | Orbe disparado pelo chefe (`Enemy.Boss`) | `BossShot`: `Glitch_14` com tom 0,85 (antes o `MissileLaunch` do jogador) |
  | Carta Mira (`EffectRunner.Arsenal`) | `TargetMarked`: `Ring_Pitched_Down` com tom 1,5 (antes o `Select` do menu) |

## Conta e ranking: login pelo Play Games no Android

- **Android com `androidWebClientId` preenchido** em
  `Resources/AstroCrawler/GameServices.json`: o botão LOGAR (Ajustes e pop-up
  "Salve seu progresso") entra pelo Play Games, sem navegador.
  `AstroGames.requestServerAccess` garante o login no Play Games (abre a folha
  do Play Games só se o jogador não estiver conectado) e pede um código de
  servidor de uso único; `AccountService.OnPlayGamesCode` troca o código em
  `AuthenticationService.SignInWithGooglePlayGamesAsync` e segue o fluxo de
  save na nuvem de sempre. O mesmo login do Play Games é o do ranking do Modo
  Infinito (`Leaderboards`), que continua entrando sozinho ao abrir o jogo.
- Em Ajustes, abaixo de CONTA, aparece o nome do Play Games (guardado na mesma
  chave do e-mail, `AstroCrawler.Account.v1.email`).
- **Quem já tem conta Unity** (login pelo navegador) continua nela. Enquanto
  estiver conectado no Android, o jogo vincula o Play Games a essa conta uma
  vez, em silêncio (`LinkPlayGamesInBackground`, marca
  `AstroCrawler.Account.v1.playGamesLinked.<playerId>`); depois disso, entrar
  pelo Play Games abre o mesmo save. Se esse Play Games já pertence a outra
  conta, nada muda.
- **Sair:** encerra a conta do jogo; o Play Games v2 não tem logout, então o
  ranking continua conectado e LOGAR volta à mesma conta com um toque.
- **Sem `androidWebClientId`** (ou no iOS): login Unity pelo navegador, como
  antes. O ranking não depende desse campo.
- **Configuração fora do jogo (pendente, usuário):** credencial "Servidor de
  jogo" no Play Console (Play Games Services → Configuração → Credenciais)
  com um cliente OAuth do tipo "Aplicativo da Web"; no Unity Dashboard,
  Player Management → Identity providers → Google Play Games com o ID e a
  chave secreta desse cliente; copiar o ID do cliente para
  `androidWebClientId` (feito em 09/12/2026).

## Divulgação do Astro Survivor em Ajustes (`UI/GameUI.Menu.cs`)

- Um card leva para a página do Astro Survivor na Play Store
  (`https://play.google.com/store/apps/details?id=com.Ely.AstroSurvivor`,
  constante `AstroSurvivorUrl`, aberta com `Application.OpenURL`).
- Conteúdo: ícone do Astro Survivor
  (`Resources/AstroCrawler/Art/CrossPromo/AstroSurvivorIcon.png`, 256 px,
  importado como Sprite), "OUTRO JOGO DOS MESMOS DESENVOLVEDORES", o nome
  "ASTRO SURVIVOR" (não traduzido) e o botão VER. O card inteiro é tocável,
  não só o botão.
- **Retrato:** é a nona linha do painel de Ajustes (`BuildAstroSurvivorRow`);
  `SettingsRows` vale 9 em retrato e 8 em paisagem.
- **Paisagem:** é um card vertical à direita do painel
  (`BuildAstroSurvivorCard`), porque o painel já ocupa a altura toda.
- **Privacidade dos anúncios** (`UI/GameUI.Ads.cs`): em retrato continua
  centrado abaixo do painel. Em paisagem vai para a coluna vazia à esquerda do
  painel, alinhado embaixo, com 340 de largura e o rótulo em duas linhas;
  antes, com o banner, ele cobria a linha "Notas da versão".
- Textos: português, inglês e espanhol no código; alemão, francês e italiano
  em `Localization/de|fr|it.json`. Japonês, coreano, chinês e hindi caem no
  inglês, porque as fontes desses idiomas são subconjuntos e os glifos novos
  exigiriam regerar as fontes.
- Nenhum evento de analytics registra o toque.

## Histórico

### 08/12/2026 — Ajustes: card do Astro Survivor

- **Pedidos do usuário:**
  1. colocar no menu de opções um botão divulgando o Astro Survivor, com o
     link da Play Store, no estilo do card "outro jogo dos mesmos
     desenvolvedores" que o Astro Survivor usa para o Astro Blitz;
  2. corrigir "Privacidade dos anúncios" cobrindo "Notas da versão" em
     paisagem.
- **O que mudou:** seção "Divulgação do Astro Survivor em Ajustes" acima.
- **Arquivos:** `UI/GameUI.Menu.cs`, `UI/GameUI.Ads.cs`, `UI/GameUI.cs` (`LayoutVersion` 37 → 38,
  para uma cena assada antes ser reconstruída), `Localization/de.json`,
  `fr.json`, `it.json` e o ícone novo em `Art/CrossPromo/`.
- **Validação executada:**
  - compilação no editor, sem erros;
  - Play Mode em 1080 × 1920 com banner de teste: a nona linha cabe acima de
    "Privacidade dos anúncios";
  - Play Mode em 2340 × 1080 com banner de teste: o card fica à direita do
    painel e "Privacidade dos anúncios" à esquerda, sem cobrir nenhuma linha;
  - o toque não foi testado (abriria o navegador), nem num aparelho.
- **Pendência:** a cena não foi assada de novo (Tools > AstroCrawler >
  Reassar interface).

### 09/12/2026 — ID do cliente Web do Play Games cadastrado

- `GameServices.json`: `androidWebClientId` preenchido com o cliente OAuth
  "Aplicativo da Web" informado pelo usuário (diferente do cliente Android
  `...enta9s741...`, que fica só no Play Console). Com isso, no Android, o
  login da conta passa a ser pelo Play Games.
- Segundo o usuário, o provedor Google Play Games foi configurado no Unity
  Dashboard (não conferido por mim). Pendências: build nova e teste em
  aparelho com conta testadora; conferir se o SHA-1 do cliente Android é o da
  chave de assinatura do app.

### 08/12/2026 — Login da conta pelo Play Games no Android

- **Pedido do usuário:** login do jogo pelo Play Games na build Android, para
  os jogadores aparecerem no ranking. Escolha: o Play Games passa a ser o
  login da conta (save na nuvem) no Android, não só do ranking.
- **Arquivos:** `Assets/Plugins/Android/AstroGames.java`
  (`requestServerAccess`, evento `serverAuth`), `Scripts/Game/Leaderboards.cs`
  (`androidWebClientId`, `CanProvideServerAuth`, `RequestServerAuthCode`),
  `Scripts/Game/AccountService.cs` (login e vínculo pelo Play Games),
  `Resources/AstroCrawler/GameServices.json` (campo `androidWebClientId`
  vazio). Cópias anteriores em `_Archive/Login_PlayGames_2026-12-08/`.
- **Validação executada:** `Assembly-CSharp` compilado na Unity 6000.3.14f1
  com os defines do Android (`UNITY_ANDROID`, sem `UNITY_EDITOR`), sem erros.
  O Java **não** foi compilado (só num build Gradle) e nada foi testado em
  aparelho.
- **Pendências:** configurar o cliente Web no Play Console e no Unity
  Dashboard e preencher `androidWebClientId` (sem isso o comportamento é o de
  antes); build nova e teste em aparelho com conta de testador; jogadores que
  hoje estão **desconectados** de uma conta Unity, ao entrar pelo Play Games no
  Android, recebem conta nova (o save antigo segue na conta Unity, acessível
  pelo iOS). Sem textos novos: as frases do pop-up ("salvar seu progresso na
  nuvem") continuam valendo.


### 08/12/2026 — FTUE: partida tutorial e apresentação do menu

- **Pedido do usuário:** aplicar a proposta de FTUE mantendo o calendário de
  5 dias.
- **Alteração:** ver a seção "FTUE".
- **Arquivos:**
  - novos: `Game/FtueState.cs` e `UI/GameUI.Ftue.cs`;
  - alterados: `Game/RunController.cs`, `Game/ProgressSnapshot.cs`,
    `Game/StarterPack.cs`, `Combat/PlayerShip.cs`, `Combat/CombatWorld.cs`,
    `Cards/CardSystem.cs` (`PrepareChoicesFrom` e o `RefreshChoice` com lista
    preferida), `UI/CardWidget.cs`, `UI/GameUI.cs`, `UI/GameUI.Run.cs`,
    `UI/GameUI.Hud.cs`, `UI/GameUI.Ads.cs`, `UI/GameUI.Menu.cs`,
    `UI/GameUI.Welcome.cs`, `UI/GameUI.Rewards.cs`, `UI/GameUI.Starter.cs` e
    `UI/GameUI.ReleaseNotes.cs`.
  - Os `.meta` dos arquivos novos são gerados pelo Unity.
- **Validação executada:** compilação com o Roslyn do Unity (`.rsp` atual do
  editor com os dois arquivos novos), sem erros.

  **Não** testado em jogo: o Unity estava fechado.
- **Pendências:**
  - Testar a FTUE inteira no editor: "ZERAR ATRIBUTOS", depois a partida
    tutorial, a vitória, cada passo do menu e o Nível 2.
  - Testar o reviver grátis e a derrota forçada da emboscada.
  - Conferir a posição da camada de destaque em retrato e paisagem.

### 08/12/2026 — Troca de cartas na escolha de melhoria

- **Pedido do usuário:** um refresh individual por carta na escolha de
  melhoria da partida, com uma troca grátis e as outras pagas com anúncio.
- **Decisões de design** (ver a seção "Troca (refresh) de cartas"):
  - a troca grátis vale por tela de escolha, não por run;
  - as trocas por anúncio não têm limite;
  - o Premium troca sem vídeo;
  - a escolha de aliada fica de fora.
- **Arquivos:** `Assets/AstroCrawler/Scripts/Cards/CardSystem.cs`,
  `Game/RunController.cs`, `UI/CardWidget.cs`, `UI/GameUI.Run.cs`,
  `UI/GameUI.Ads.cs` e `UI/GameUI.cs`.
- **Validação executada:** compilação com o Roslyn do Unity (`.rsp` atual do
  editor), sem erros.

  **Não** testado em jogo: o Unity estava fechado.
- **Pendências:**
  - testar no editor a troca grátis, o rótulo mudando para anúncio e o
    layout em retrato e paisagem;
  - testar o anúncio num aparelho ou com a prévia de anúncios do editor;
  - acompanhar quantas trocas por anúncio os jogadores fazem, para decidir se
    vale um limite por escolha;
  - assar a cena de novo (Tools > AstroCrawler > Reassar interface).

### 08/12/2026 — Botões e iniciar fase com sons sintetizados no tom da música

- **Alteração:** `Tap`, `Back`, `Navigate`, `Toggle`, `Select`, `Denied` e
  `Play` passam a usar 7 sons novos (`Audio/UI/Cozy/Cozy_*.wav`), gerados
  pelo script novo `Tools/audio/synth_cozy_ui.py`; novo valor `CoinLanded`
  no fim do enum `Sound`, usado pelo `CoinBurst` com o clique antigo, para a
  contagem de moedas não mudar; importação PCM para a pasta `Cozy`.
- **Motivo:** pedido do usuário: manter a música, trocar o som dos botões e
  o de iniciar fase. O usuário ouviu três prévias (kalimba, madeira, misto) e
  escolheu "misto"; pediu também para manter o som das moedas.
- **Arquivos:** novos `Tools/audio/synth_cozy_ui.py` e
  `Assets/AstroCrawler/Audio/UI/Cozy/Cozy_{Tap,Back,Navigate,Toggle,Select,Denied,Play}.wav`
  (+ `.meta` gerados pela Unity); alterados
  `Assets/AstroCrawler/Editor/AstroCrawlerSoundBuilder.cs`,
  `Assets/AstroCrawler/Scripts/Audio/SoundDirector.cs`,
  `Assets/AstroCrawler/Scripts/UI/CoinBurst.cs`,
  `Assets/AstroCrawler/Database/SoundLibrary.asset` (regerado), este
  documento. Cópia dos originais em `_Archive/SomBotoes_2026-12-08/`.
- **Validação executada:** os 7 arquivos do jogo são idênticos, byte a byte,
  aos que o usuário ouviu nas prévias; medição com ffmpeg: centroide
  espectral ~0,9–1,4 kHz e planura ~0,1 (antes ~4,9 kHz e ~0,5 no `Tap`).
  Na Unity (6000.3.14f1, via MCP, fora do Play Mode): recompilação sem erros
  nem avisos; **Gerar SoundLibrary** com 34 sons; leitura do asset: os 7
  cues apontam para `UI/Cozy/` com os volumes da tabela, importados como PCM
  mono `DecompressOnLoad` (a Unity otimizou `Cozy_Select` e `Cozy_Play` para
  ~26 kHz, acima do que esses sons contêm); `CoinLanded` continua no
  `Click_Scoop_Up`. Nenhum outro `.meta` de áudio mudou. **Não** ouvido no
  jogo nem testado em Play Mode ou aparelho.
- **Pendências:** ouvir no aparelho com a música por baixo e ajustar os
  volumes (0,12–0,35) se algum som sobressair ou sumir; o warp (logo após
  JOGAR) continua com `AreaAbility`; `Hover` (só mouse) continua com o
  clique antigo.

### 08/12/2026 — Áudio do combate: abate, XP, subida de nível, chefe (só código e clipes existentes)

- **Alteração:**
  - `SoundDirector`: variante de `PlayStreak` com janela/topo/passo
    configuráveis (a sequência agora conta repetições), `PlayAtPitch`,
    proteção de cauda por voz (`keepTail`) e 4 sons novos no fim do enum
    (`XpPickup`, `LevelUp`, `BossShot`, `TargetMarked`);
  - `SoundLibrary.Cue.keepTail`;
  - tabela do `AstroCrawlerSoundBuilder`: ver a tabela "Combate" na seção
    "Áudio";
  - `CombatWorld`: abate com sequência crescente; `RunController.AddXp`:
    tique de XP e batida de subida de nível; `Enemy.Boss`: `BossShot`;
    `EffectRunner.Arsenal` (Mira): `TargetMarked`.
- **Motivo:** pedido do usuário de seguir para o combate. Achados da análise:
  abate e dano usavam a mesma família (glitch); tiro, acerto, coleta de XP e
  subida de nível eram mudos (`onLevelUp` não tinha ouvinte); o ataque do
  chefe tocava o som do míssil do jogador; a Mira tocava um clique de menu;
  e os abates em sequência podiam cortar o impacto de 3 s do chefe.
- **Arquivos (em `Assets/AstroCrawler/`):** `Scripts/Audio/SoundDirector.cs`,
  `Scripts/Data/SoundLibrary.cs`, `Editor/AstroCrawlerSoundBuilder.cs`,
  `Database/SoundLibrary.asset` (regerado), `Scripts/Combat/CombatWorld.cs`,
  `Scripts/Combat/Enemy.Boss.cs`, `Scripts/Combat/EffectRunner.Arsenal.cs`,
  `Scripts/Game/RunController.cs`; este documento. Cópia dos originais em
  `_Archive/SomCombate_2026-12-08/`. Nenhum arquivo de áudio editado
  (`Reservado/Tone1A_Double.wav` passou a ser usado).
- **Validação executada (Unity 6000.3.14f1, via MCP, fora do Play Mode):**
  - recompilação sem erros nem avisos; **Gerar SoundLibrary**: "33 sons,
    ligada ao GameDatabase", nenhum clipe faltando; só o asset mudou;
  - teste com um `SoundDirector` temporário e cooldowns zerados: 18 abates
    seguidos tocaram 1,00 ×3 → 1,12 ×3 → 1,26 ×3 → 1,50 ×3 → 1,68 ×3 → 2,00
    ×3; `BossDown` seguido de 20 abates continuou tocando (cauda protegida);
    `XpPickup` em 1,20 tocou em 1,20; `LevelUp` saiu em 1,498 nas duas
    camadas;
  - **não** verificado: escuta, Play Mode, aparelho, densidade real de
    abates por segundo e se o tom do abate cansa numa onda longa.
- **Pendências:**
  - ouvir uma onda cheia e o chefe; se o abate tonal cansar, subir
    `KillsPerStep` ou o cooldown (0,07 s) em `CombatWorld`/tabela;
  - o tique de XP e o abate podem soar juntos o tempo todo nas ondas
    grandes; o volume do tique (0,12) é o primeiro ajuste a testar;
  - `High_Click_1` também é o `Hover` (só com mouse); no PC os dois soam
    iguais;
  - fora do alcance do código: som de acerto/crítico, música própria do
    chefe e do combate (hoje o mesmo loop de 37 s do menu).

### 08/12/2026 — Áudio cozy fora do combate (só código e clipes existentes)

- **Alteração:**
  - `SoundDirector`: tom por passo de escala (`PlayStep`), sequência
    crescente (`PlayStreak`), gesto de recompensa (`PlayReward`), sons
    agendados em tempo real, e 3 sons novos no fim do enum (`Confirm`,
    `Reward`, `CardRevealed`);
  - `SoundLibrary.Cue`: campo `pitch` (tom base);
  - tabela do `AstroCrawlerSoundBuilder`: `Denied` trocado de `Glitch_16`
    para `Click_Pitched_Down` com tom 0,75; `Defeat` sem a camada
    `Glitch_14`; cues novos `Confirm` (`Tone1C_FifthUp`), `Reward`
    (`Tone1B_OctaveUp` + `Ring_Pitched_Up`) e `CardRevealed`
    (`Tone1B_MajorTriadUp` + `Tone1B_OctaveUp`);
  - chamadas trocadas nas telas listadas na seção "Áudio".
- **Motivo:** pedido do usuário de uma identidade sonora cozy só fora do
  combate, começando pelo que dá para fazer sem sons novos. Antes, um único
  som (`Purchase`) servia a ~10 situações diferentes (gastar, receber e até a
  internet voltar), o "negado" era um glitch, as moedas e as batidas da
  revelação de carta repetiam o mesmo som enquanto o visual crescia, e a
  virada de carta do hangar era igual à escolha de carta em combate.
- **Arquivos (em `Assets/AstroCrawler/`):** `Scripts/Audio/SoundDirector.cs`,
  `Scripts/Data/SoundLibrary.cs`, `Editor/AstroCrawlerSoundBuilder.cs`,
  `Database/SoundLibrary.asset` (regerado), `Scripts/UI/CoinBurst.cs`,
  `Scripts/UI/GameUI.UpgradeJuice.cs`, `GameUI.Upgrades.cs`,
  `GameUI.Rewards.cs`, `GameUI.Ads.cs`, `GameUI.ReleaseNotes.cs`,
  `GameUI.Welcome.cs`, `GameUI.Starter.cs`, `GameUI.ShipStore.cs`,
  `Scripts/Game/ConnectivityGuard.cs`; este documento. Cópia dos originais em
  `_Archive/SomCozy_2026-12-08/`. Nenhuma cena ou prefab alterado; nenhum
  arquivo de áudio editado.
- **Validação executada (Unity 6000.3.14f1, via MCP, fora do Play Mode):**
  - recompilação do projeto sem erros nem avisos no console;
  - **Gerar SoundLibrary**: "29 sons, ligada ao GameDatabase", nenhum clipe
    faltando; só o `SoundLibrary.asset` mudou (nenhum `.meta` de áudio);
  - leitura do asset: `Denied` = `Click_Pitched_Down` com tom 0,75, `Defeat`
    sem camada, `Confirm`/`Reward`/`CardRevealed` com os clipes acima;
  - teste com um `SoundDirector` temporário: `StepRatio` 0–6 = 1,000 /
    1,122 / 1,260 / 1,498 / 1,682 / 2,000 / 2,245; `Select` no passo 3 tocou
    em 1,498; `PlayStreak` com cooldown zerado subiu 1,000 → 1,122 → 1,260 →
    1,498 → 1,682 e parou no passo 4. Esse teste achou um defeito — um toque
    barrado pelo cooldown também subia a sequência — corrigido antes desta
    entrada (o passo só avança quando o som toca);
  - **não** verificado: escuta real, Play Mode, aparelho, sons agendados
    (`PlayReward`, segunda nota) rodando no `Update`.
- **Pendências:**
  - ouvir no aparelho: os clipes não foram escutados por quem fez a mudança;
    o tom relativo entre `Select` e `Reward` não foi medido, então a
    "resolução" da contagem de moedas é uma aposta;
  - `Purchase` continua usando `Ring_Pitched_Up`, o clipe mais baixo do
    projeto (média −44 dB); subir exige editar ou trocar o arquivo;
  - `Denied` também toca na escolha de posição da aliada (Esquadrão), que é
    durante a run;
  - fora do alcance do código: música própria do menu (hoje a mesma faixa de
    37 s da run), som próprio do warp (usa `AreaAbility`), música abafada na
    pausa (o filtro afetaria também os efeitos, que estão no mesmo objeto).

### 08/12/2026 — Retrato: JOGAR das fases, hangar, HUD e página de modos

- **Pedidos do usuário (prints em retrato):**
  1. o botão JOGAR da página de fases tinha uma "mancha" de brilho parada na
     borda esquerda;
  2. no hangar, os cards estavam baixos demais e as setas não estavam
     alinhadas com o centro do card;
  3. no HUD, as melhorias deviam ir para cima, com as barras de vida e XP
     menores, a barra de XP sem texto e o nível como ícone;
  4. na página de modos, tirar o nome da nave de cada card e impedir que os
     cards fiquem por cima do botão voltar.
- **Causas e alterações:**
  1. `UIFactory.AddShine` calculava o percurso pelo `sizeDelta.x`, que é
     negativo num botão esticado entre âncoras (o JOGAR da página de fases em
     retrato), e o brilho nunca saía da borda. Agora mede `button.rect` a
     cada quadro.
  2. `FitHangarCard` centraliza o card e põe as setas no centro dele (ver a
     seção do hangar). Saíram `HangarSpareBelowShare` e
     `CarouselArrowYPortrait`.
  3. Ver a seção "HUD da run em retrato".
  4. Ver a seção "Página de modos em retrato". Os cards tinham posição fixa
     pensada para a tela cheia; com o banner, o de cima subia sobre o botão
     voltar.
- **Arquivos:** `Assets/AstroCrawler/Scripts/UI/UIFactory.cs`,
  `UI/GameUI.Hangar.cs`, `UI/GameUI.Hud.cs`, `UI/GameUI.Modes.cs`,
  `UI/GameUI.Ads.cs` (chama `FitModesCards` quando o banner muda) e
  `UI/GameUI.cs` (`LayoutVersion` 35 → 36). A cena não foi assada de novo.
- **Validação executada:**
  - compilação com o Roslyn do Unity e recompilação no editor, sem erros;
  - Play Mode em 9:16 com banner de teste (o console confirmou a reconstrução
    do HUD pela nova `LayoutVersion`):
    - **Modos:** os cards começam abaixo do voltar, e as linhas mostram só
      progresso e recorde (`print_modos_retrato.jpg`);
    - **Fases:** sem a mancha parada no JOGAR (`print_fases_jogar.jpg`). O
      brilho passando não foi capturado: ele dura 0,75 s a cada 4 s;
    - **Hangar:** card centralizado e setas no centro dele
      (`print_hangar_retrato_centro.jpg`);
    - **HUD (Esquadrão, nível 1–2):** painel estreito, selo "1", barra de XP
      só azul e bandeja de melhorias no topo, ao lado do painel
      (`print_hud_retrato.jpg`, `print_hud_retrato_topo.jpg`).
- **Não verificado:**
  - a bandeja com 2 linhas de ícones empurrando a trilha de ondas para baixo
    (o teste parou no nível 2 porque outro app ficou na frente do Unity);
  - o HUD em paisagem com o selo de nível;
  - aparelho real.
- **Pendências:** assar a cena de novo (Tools > AstroCrawler > Reassar
  interface) para o jogo não reconstruir o HUD na abertura.

### 08/12/2026 — Esquadrão: aliadas sumiam depois de cada chefe

- **Problema (relato do usuário):** as naves aliadas sumiam em alguns
  momentos. O `SquadronWing` era criado por `AbilitySpawner.Create`, que o
  colocava em `CombatWorld.effectRoot`, a pasta das habilidades temporárias.
  Ao derrotar um chefe, `WaveController` chama `CombatWorld.ClearAll`, que
  destrói tudo nessa pasta. No Esquadrão, o chefe vem a cada 5 ondas
  (`StageCatalog`, `slot == 4`). Com isso:
  - as aliadas sumiam pelo resto da run;
  - os botões das habilidades delas continuavam (ficam na `PlayerShip`);
  - as escolhas de aliada paravam, porque `wing` virava nulo.

  O `AbilitySpawner` também tocava o som de habilidade de área ao criar a
  ala.
- **Alteração:** `SquadronWing.Create` cria o próprio objeto como filho direto
  do `CombatWorld`. A limpeza entre ondas não o alcança, e o `TearDown`
  continua destruindo-o no fim da run.
- **Arquivos:** `Assets/AstroCrawler/Scripts/Combat/SquadronWing.cs`.
- **Validação executada:**
  - compilação com o Roslyn do Unity e recompilação no editor, sem erros;
  - conferido no código que `ClearAll` só esvazia `effectRoot` e que nada mais
    apaga filhos do `CombatWorld`.

  **Não** verificado em jogo: o teste no Play Mode parou no nível 2, antes do
  primeiro chefe, porque outro app ficou na frente do Unity.
- **Pendências:**
  - jogar uma run do Esquadrão até depois do chefe da onda 5 e conferir que
    as aliadas continuam lá;
  - a aliada da posição de cima ainda fica alguns segundos atrás dos avisos
    "ONDA N" / "ONDA N LIMPA" (questão de layout, não corrigida).

### 08/12/2026 — Esquadrão: cards de aliada crescendo e nave principal oferecida

- **Problemas (print do usuário, retrato):**
  1. Na escolha de nave aliada, alguns cards ficavam grandes e se
     sobrepunham. Em retrato, `RefreshWingmanOffers` reduz os cards (cerca de
     0,75) para caberem lado a lado. Mas o `ButtonFeedback` de cada botão
     guardava a escala da construção (1) e, ao passar o mouse, tocar ou
     soltar, animava o card de volta para 1.
  2. A nave principal podia aparecer como opção de aliada. O sorteio só
     excluía as naves já na ala.
- **Alteração:**
  - `ButtonFeedback.SetBaseScale`: novo método para o dono de um botão
    informar a escala de repouso. `RefreshWingmanOffers` passa a escala
    reduzida, e as animações de toque e de mouse passam a girar em torno
    dela.
  - `RunController.PrepareWingmanOffers` exclui a nave pilotada também no
    caso de reserva (quando todas as elegíveis já estão na ala).
- **Arquivos:** `Assets/AstroCrawler/Scripts/UI/ButtonFeedback.cs`,
  `Assets/AstroCrawler/Scripts/UI/GameUI.Squadron.cs` e
  `Assets/AstroCrawler/Scripts/Game/RunController.cs`.
- **Validação executada:**
  - compilação com o Roslyn do Unity (`.rsp` atual do editor) e recompilação
    no editor, sem erros;
  - Play Mode em 9:16 (retrato), numa run do Esquadrão até o nível 3:
    - as ofertas foram Aurora Médica, Bastião Aegis e Orion, sem a
      Vanguarda-7;
    - passar o mouse pelos 3 cards deu só o leve aumento de foco (1,04× da
      escala reduzida), sem sobreposição;
    - tocar no Bastião abriu "ESCOLHA A POSIÇÃO", e "TROCAR NAVE" voltou com
      os 3 cards do mesmo tamanho (`print_esquadrao_ofertas_retrato.jpg`).

  A exclusão da nave principal foi verificada numa única oferta; o sorteio
  é aleatório, e a garantia vem do filtro no código.
- **Pendências:** conferir em aparelho real (toque).

### 26/11/2026 — Hangar: centralização e cards cortados

- **Problemas (print do usuário, paisagem):**
  1. a nave escolhida não ia para o centro da tela. Tocar num card vizinho o
     selecionava onde ele estava, meio fora da tela. Além disso, em paisagem
     a primeira e a última nave nunca conseguiam ficar no centro, porque o
     conteúdo não tinha folga nas pontas (`ShipCarouselPad` é 0 em
     paisagem);
  2. os cards eram cortados em cima (selo "BLOQUEADA") e embaixo (botões de
     preço/compra). O card tem 900 unidades de altura, mais o selo, e não
     cabia no espaço entre o título e o banner. A animação de seleção também
     reescrevia a escala dos cards para 1.
- **Alteração:** ver a seção "Hangar: carrossel de naves".
- **Arquivos:** `Assets/AstroCrawler/Scripts/UI/GameUI.Hangar.cs` e
  `Assets/AstroCrawler/Scripts/UI/CarouselSnap.cs` (novo `SetFirstCentre`).
  Nada da cena precisou ser refeito: tudo roda em tempo de execução.
- **Validação executada:**
  - compilação com o Roslyn e recompilação no editor, sem erros;
  - Play Mode em QHD (2560×1440, paisagem) com o banner de teste:
    - a Vanguarda-7 (primeira nave) abriu no centro;
    - tocar no card do Bastião o trouxe ao centro e o selecionou;
    - o Espectro (bloqueado) apareceu inteiro, com o selo "BLOQUEADA" e os
      botões de preço;
    - a Orion (última nave) também centralizou;
  - Play Mode em 9:16 (retrato): a Vanguarda-7 abriu centralizada e o card
    coube inteiro.

  Prints: `print_hangar_paisagem_selecao.jpg`,
  `print_hangar_paisagem_bloqueada.jpg`, `print_hangar_paisagem_ultima.jpg` e
  `print_hangar_retrato.jpg`. A nave selecionada foi devolvida à Vanguarda-7
  depois do teste.
- **Observações:**
  - Tocar num card bloqueado continua tentando comprar a nave na hora. Isso
    já era assim e não foi alterado; agora o card também vai para o centro.
  - Ao sair do Play aparece um `NullReferenceException` em
    `GameUI.UnsubscribeRun` (`GameUI.cs:318`). Ele já existia e não tem
    relação com esta alteração.
- **Pendências:** conferir em aparelho real, sobretudo em celulares em
  paisagem com tela mais baixa que 16:9.

### 26/11/2026 — Naves de Natal fora do sorteio de aliadas

- **Alteração:** `noel`, `arvore` e `neve` não aparecem mais como opção de nave
  aliada no Modo Esquadrão. Isso vale também no caso de reserva, quando todas
  as elegíveis já estão na ala: antes esse caso voltava a usar todas as
  naves.
- **Motivo:** pedido do usuário; as naves de Natal ainda não estão prontas.
- **Arquivos:** `Assets/AstroCrawler/Scripts/Game/RunController.cs` (novo
  `IsWingmanEligible`, usado em `PrepareWingmanOffers`).
- **Validação executada:**
  - compilação com o Roslyn do Unity, sem erros;
  - conferência em `ships.json`: restam 5 naves elegíveis, o suficiente para
    3 ofertas por escolha.

  **Não** foi testado em jogo (o sorteio é aleatório e a regra é um filtro
  direto).
- **Pendências:** quando as naves de Natal ficarem prontas, elas voltam ao
  sorteio ao sair da lista de `ShipUnlocks.IsAvailableForAcquisition`. Isso
  também as libera na loja.

### 26/11/2026 — Menu em retrato: chip "NÍVEL" sobre "MODO DE JOGO"

- **Problema:** em retrato, o chip "NÍVEL 0" da nave cobria a legenda "MODO DE
  JOGO" (print do usuário, com banner de anúncio). As peças da nave tinham
  posições fixas em volta do centro da área livre, e essa área encolhe em
  telas mais baixas e com o banner. Não tem relação com o Modo Esquadrão.
- **Alteração:** as peças da nave passaram para um grupo `HeroContent`, que o
  novo componente `HeroFit` reduz para caber na `HeroZone`.
- **Arquivos:** `Assets/AstroCrawler/Scripts/UI/GameUI.Menu.cs` (`BuildHero`)
  e `Assets/AstroCrawler/Scripts/UI/HeroFit.cs` (novo; o `.meta` foi gerado
  pelo Unity).
- **Validação executada:** compilação com o Roslyn e recompilação no editor,
  sem erros. Play Mode com a janela Game em 9:16 e banner de teste: o chip
  "NÍVEL 0" ficou acima de "MODO DE JOGO", sem sobrepor
  (`print_menu_retrato_nivel.jpg`). Com a janela Game pequena, o grupo
  encolheu como esperado.
- **Pendências:** conferir em aparelho real e em paisagem; pela conta, em
  paisagem a área livre sobra e a escala fica 1.

### 26/11/2026 — Esquadrão: 3 posições em triângulo

- **Alteração:** as aliadas passam de 4 cantos para **3 posições em
  triângulo** ao redor da nave principal (em cima, embaixo à esquerda,
  embaixo à direita).
  - A escolha de aliada acontece nos níveis 3, 6 e 9.
  - São até 4 habilidades no total (a principal mais 3).
  - A tela de escolha mostra as posições em triângulo.
  - Os textos dizem "posição" e "de 3".
- **Motivo:** pedido do usuário.
- **Arquivos:** `Combat/SquadronWing.cs` (`SlotCount` = 3, `SlotRadius`,
  `SlotOffset`), `UI/GameUI.Squadron.cs` (layout e textos),
  `UI/GameUI.Modes.cs` (descrição do modo) e `UI/ShipAbilityButton.cs`
  (comentário). O resto usa `SquadronWing.SlotCount` e se ajusta sozinho.
- **Validação executada:**
  - compilação com o Roslyn do Unity e recompilação no editor, sem erros;
  - Play Mode (Game view em paisagem), numa run do Esquadrão: no nível 3
    apareceu "Posições livres: 3 de 3";
  - a tela "ESCOLHA A POSIÇÃO" mostrou as 3 posições em triângulo ao redor da
    nave principal, sem encostar no "TROCAR NAVE";
  - a Orion, posta na posição de cima, apareceu acima da nave na arena, com o
    botão da habilidade dela ao lado do principal;
  - no nível 4 o sorteio trouxe "Tiro Explosivo", carta da Orion.

  Prints: `print_esquadrao_triangulo.jpg` e `print_esquadrao_triangulo_arena.jpg`.
- **Ajuste após o teste:** a descrição do cartão do modo ficou longa e cobria
  a linha "VANGUARDA-7 · RECORDE". Foi encurtada para "…troque a melhoria por
  uma nave aliada (até 3, em triângulo)." Esse ajuste só foi compilado, não
  visto no jogo.
- **Observação de layout:** a aliada da posição de cima fica no mesmo lugar
  em que aparecem os avisos "ONDA N" / "ONDA N LIMPA", que a cobrem por
  alguns segundos.
- **Observação:** antes desta alteração o disco ficou cheio. Foi liberado
  espaço apagando o ambiente Python temporário desta sessão (na pasta
  temporária, fora do projeto).

### 26/11/2026 — Espessura uniforme nos ícones das cartas

- **Alteração:** todos os 54 ícones de carta passam a ter traço de 4,7% da
  largura:
  - 20 artes de carta novas em `Art/CardIcons`;
  - os 5 ícones preenchidos viraram contorno;
  - os glifos de código foram unificados e ganharam antialiasing.
- **Motivo:** o usuário viu ícones com linhas muito grossas e outros com
  linhas finas.
- **Arquivos:**
  - novos: `Assets/AstroCrawler/Resources/AstroCrawler/Art/CardIcons/` (20
    PNGs e `.meta`, com as configurações de sprite copiadas de
    `ic_barragem.png.meta` e GUIDs novos) e `CardIcons.meta`;
  - alterados: `Scripts/Art/ArtLibrary.cs` (`CardArt`, `EffectIcon`) e
    `Scripts/UI/CardIconFactory.cs` (`Stroke`, rasterização 128 px com
    antialiasing, `Plus`, `OutArrow`, `Box` e tabela de offsets).
  - Os PNGs originais não foram alterados.
- **Validação executada:**
  - medição da espessura de cada arte, antes e depois (transformada de
    distância sobre o esqueleto);
  - folha de contato dos 54 ícones, com os glifos renderizados por um porte
    automático da função de desenho C#;
  - compilação com o Roslyn do Unity e importação no editor (20 texturas
    importadas, recompilação sem erros);
  - Play Mode: página Deck Base e escolha de melhoria inicial (Cadência
    Aumentada, Cura por Abate e Escudo Recarregável), com traços iguais e na
    cor da carta. Print em `print_icones_escolha.jpg`.
- **Pendências:**
  - o escudo vem de uma arte de 24 px, então o contorno tem leve ondulação;
    uma arte vetorial nova resolveria;
  - nem todos os 54 ícones foram vistos dentro do jogo, só na folha de
    contato.

### 26/11/2026 — Ícones das cartas na cor da carta

- **Alteração:** os ícones das cartas usam a cor exata da carta. A arte
  colorida (o escudo bege da Defesa) é convertida para branco em tempo de
  execução antes de ser tingida.
- **Motivo:** o usuário viu ícones com cor diferente da carta (ex.: escudo na
  carta de nível 1, que é branca).
- **Arquivos:** `Assets/AstroCrawler/Scripts/UI/CardIconFactory.cs`
  (`Monochrome`, `importedArt`, ajuste em `CenterArtwork`) e
  `Assets/AstroCrawler/Scripts/UI/CardWidget.cs` (cor do ícone). Nenhuma arte
  (PNG) foi alterada.
- **Validação executada:**
  - análise de cor de todas as 20 artes de ícone de carta (leitor PNG em
    Python), que identificou só `ShieldIcon.png` como colorida;
  - compilação com o Roslyn do Unity 6000.3.14f1, sem erros.

  **Não** foi vista em Play Mode: o Unity estava fechado.
- **Pendências:** conferir em jogo a carta Defesa nos níveis 1, 2 e 3 e o
  ícone dela no HUD.

### 26/11/2026 — Animação de "habilidade pronta"

- **Alteração:** os botões de habilidade (o principal e os das aliadas) ganham
  uma animação contínua enquanto podem ser tocados:
  - o botão "respira" (escala de até +6%, ciclo de 1,1 s);
  - um halo suave na cor da nave pulsa atrás dele;
  - um contorno hexagonal se expande e some a cada 1,4 s.

  A animação para assim que o botão deixa de estar disponível (em recarga,
  com a habilidade ativa, em pausa ou durante uma escolha de melhoria). O
  "punch" do ícone ao ficar pronto continua igual.
- **Motivo:** pedido do usuário, para indicar que a habilidade está
  disponível para uso.
- **Arquivos:** `Assets/AstroCrawler/Scripts/UI/ShipAbilityButton.cs`
  (`BuildReadyFx`, `TickReadyFx`, imagens `ReadyHalo` e `ReadyRing` criadas
  em tempo de execução). O prefab `ShipAbilityButton` não foi alterado.
- **Validação executada:** compilação com o Roslyn do Unity 6000.3.14f1, sem
  erros. **Não** foi vista em Play Mode: o Unity estava fechado.
- **Pendências:** conferir no Play Mode a intensidade e o ritmo da animação, e
  se o halo ou o contorno encostam nos botões vizinhos das aliadas.

### 26/11/2026 — Esquadrão: habilidades e cartas das aliadas

- **Alteração:**
  - ao posicionar uma aliada, a habilidade especial dela vira um botão ao lado
    do da nave principal (até 5 no total);
  - as cartas exclusivas dela entram no sorteio de melhorias;
  - a grade de cantos da tela de aliada foi redimensionada, porque em
    paisagem encostava no botão "TROCAR NAVE" e cobria a nave do centro.
- **Motivo:** pedido do usuário.
- **Arquivos:** `Combat/PlayerShip.Special.cs`, `UI/ShipAbilityButton.cs`,
  `UI/GameUI.Special.cs`, `UI/GameUI.cs`, `UI/GameUI.Squadron.cs`,
  `Cards/CardSystem.cs` e `Game/RunController.cs`, todos em
  `Assets/AstroCrawler/Scripts/`. Nenhum prefab, cena ou ScriptableObject foi
  alterado: os botões extras são instâncias do prefab existente.
- **Validação executada:**
  - compilação com o Roslyn do Unity e recompilação no editor, sem erros;
  - Play Mode no Unity (Game view em paisagem), numa run do Esquadrão até o
    nível 4: no nível 3 apareceu a escolha de aliada; a Aurora Médica foi posta
    no canto superior direito; o botão rosa da habilidade dela apareceu à
    esquerda do botão principal e, ao ser tocado, entrou em recarga; no nível 4
    o sorteio trouxe "Drones Atiradores", carta exclusiva da Aurora.
- **Pendências:**
  - não testado: o novo tamanho da grade de cantos (só compilado: o Play
    seguinte não pôde ser controlado), 3 a 5 botões ao mesmo tempo, layout em
    retrato, e duas habilidades iguais ativas juntas;
  - o painel de detalhes do HUD (ícone "?") mostra só a habilidade da nave
    principal.

### 26/11/2026 — Modo Esquadrão

- **Alteração:** novo modo de jogo em que se joga com a nave padrão e, a cada
  3 níveis, a melhoria é trocada por uma nave aliada em um dos 4 cantos ao
  redor da nave principal.
- **Motivo:** pedido do usuário.
- **Arquivos:**
  - novos: `Assets/AstroCrawler/Scripts/Combat/SquadronWing.cs`,
    `Assets/AstroCrawler/Scripts/UI/GameUI.Squadron.cs`, este documento;
  - alterados: `Data/AstroEnums.cs` (enum `RunMode`), `Game/RunController.cs`,
    `UI/GameUI.cs`, `UI/GameUI.Modes.cs`, `UI/GameUI.Hangar.cs`,
    `UI/GameUI.Menu.cs`, `UI/GameUI.Hud.cs`, `UI/GameUI.Pause.cs`,
    `UI/GameUI.Run.cs`, `UI/GameUI.Warp.cs` (todos em
    `Assets/AstroCrawler/Scripts/`).
  - Nenhuma cena, prefab, Prefab Variant ou ScriptableObject foi alterado.
- **Validação executada:** compilação do `Assembly-CSharp` com o Roslyn do
  Unity 6000.3.14f1, usando o `.rsp` gerado pelo editor mais os dois arquivos
  novos — sem erros. **Não** foi executado no editor/Play Mode nem em
  aparelho: layout das telas, balanceamento e sensação de jogo não foram
  verificados.
- **Pendências:**
  - testar no Play Mode (retrato e paisagem) a página de modos com três
    cartões e a tela de escolha de aliada;
  - os `.meta` dos dois scripts novos são gerados pelo Unity ao importar;
  - não há arte própria `ic_esquadrao` (usa o sprite da nave como alternativa);
  - balanceamento de `DamageShare`, `FireIntervalScale` e `CornerOffset`
    precisa de teste em jogo;
  - textos novos estão inline com `L(...)` (PT/EN/ES), como o resto da UI;
    nos outros idiomas o jogo usa `GameLocalization.Additional(pt, en)`, como
    nos demais textos.
