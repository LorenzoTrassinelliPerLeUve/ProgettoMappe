# Allineare le matrici di Mappe alla versione 9 del prototipo di Satta (16/12/2026, 16:45)
Prototipo: `prototipo-matrici-satta.html` (+ `prototipo-dati-satta.json`), è la fonte di verità. Tutte le regole sono
state verificate contro le viste del 4g (vedi `../../../../../lavori/2026-12-16-satta-matrici/STRATEGIA-SUBVIGNETI.md`
se leggibile, altrimenti qui sotto). Ordine = priorità.

1. **Sanità** (`sanitaPre`, `dannoAnno`): per causa il MAX di `PercIntensità` nell'anno sul grappolo (organo 2), somma dei
   tipi 11 oidio, 30 fitotossicità, 32 scottatura, 73 botrite, 86 marciume acido (= `VistaIndiceAmpelopatie`), tetto 100,
   sanità = 100 − somma. Le 5 cause preselezionate; le altre (tignole, peronospora…) visibili ma «non entra nell'indice».
   Celle per data = 100 − intensità del giorno; tooltip con intensità e diffusione per causa. Colonna «nel DB» e «= DB».
   «non torna» se lo scarto dichiarato > danno rilevato.
2. **Sotto-vigneti**: entità con chiave `vigneto-sottovigneto` nell'archivio; il vigneto = media pesata sulla superficie
   dei sotto-vigneti visibili (stress per settimana arrotondato alla classe, sanità, produzione in pianta se almeno un
   sotto-vigneto ha la pesata propria, SFE, vigoria, morfologia; SFE/kg ne deriva); le celle derivate hanno il bordo
   punteggiato e non si correggono sul vigneto. «nascondi» per sotto-vigneto (flag nell'archivio, reversibile): i nascosti
   non contano. **Resto del vigneto** = pesata vigneto − somma sotto-vigneti, come sotto-vigneto in più non nascondibile
   (superficie = max(vigneto, Σ sub) − Σ sub). Viti produttive del sotto-vigneto = quota di superficie × (kg / kg per vite
   del vigneto), NON le piante dell'anagrafica. Se il resto non torna (kg/vite > 3× il vigneto o superficie ≤ 0) → avviso
   «pesata non torna» (caso Sangiovese Botro: rilievo doppio). «Completa fino alla vendemmia» su un sotto-vigneto: prima
   le settimane del vigneto, poi la vigna, poi il meteo.
3. **Produzione**: senza pesata l'indice usa la stima del 4g (`VistaIndiceProduzione`: grappoli × COALESCE(peso reale,
   peso calcolato, peso medio × (1 − danno)) / 1000) → pallino «stima»; colonna «Stima kg/vite» con la stessa formula;
   uva pesata in cantina (kg) e kg/vite degli anni prima; colonne «a macchina» solo se dichiarata; scarto «dichiarato dal
   produttore» = 100 − uva sana in cantina (Excel di Matteo come default), riaggiunto alla produzione in pianta.
4. **SFE**: valore 2026 = media delle misure dell'ultimo giorno (`VistaIndiceSFE`); proposta mai sotto l'ultima misura né
   sotto l'anno prima (il più alto fra ultima misura, anno prima, mediana anni prima × andamento 2026 dell'azienda);
   «Ricalcola le proposte» per quelle fatte con la regola vecchia; data di vendemmia in colonna; tutte le celle apribili.
5. **Vigoria/morfologia**: classe accanto al numero (vigoria da `StatoVegetativo.PunteggioVigoria`: 1,0 molto bassa, 2,3
   bassa, 3,6 medio-bassa, 4,9 media, 6,2 medio-alta, 7,5 alta, 8,8 molto alta, 10 eccessiva; morfologia 6 classi),
   nella legenda, nel popup (aggiornata mentre scrive) e nelle proposte; proposta in colonna separata con ✓/✕ e
   «accetta/scarta tutte»; ultimi 10 anni con dati + colonna media dei più vecchi; stacco fra anni prima e 2026.
6. **Sfere con i rilievi**: in ogni popup i dati che hanno generato il valore (SFE: misure con data + DB + anni prima;
   stress: rilievi con classe + max del DB; vigoria: 4 componenti della `VistaVigoria` con punteggi, rilievi visivi,
   legno, cimature; morfologia: rilievi; kg: conte grappoli, peso, pesata, peso reale del grappolo, fallanze).
7. **SFE/kg**: «nel DB» prima delle correzioni, «corretto» con la spiegazione di quale correzione l'ha cambiato; se manca la
   SFE nel DB scriverlo («SFE non misurata»).
8. **Stress**: entra nell'indice = classe più alta fino alla vendemmia (come il DB); anni prima uno per uno; «V» sulla
   settimana di vendemmia; media vigna in fondo a ogni vigna; completa = prima media della vigna, poi meteo.
9. **Varie**: invaiatura = BBCH 81; filtro per vitigno; seleziona tutti/nessuno; righe raggruppate per vigna; conferma
   per parametro + conferma finale «metti nel report»; salvataggio a lotti delle proposte con stato «in attesa».
Consegna: anteprima + schermate (le giro a Giovanni), test di parità con il prototipo sui dati di Satta 2026, rilascio.
