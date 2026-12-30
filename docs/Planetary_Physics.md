# Worlds Yet Unseen — Planetary Physics & Environmental Systems

**Stand:** 19. November 2026

**Status:** Abgestimmte Grundlagen mit dem aktuellen Gameplay-Kanon abgeglichen. Parameter und technische Umsetzung bleiben im jeweils bezeichneten Umfang offen.

**Bezug:** [Aktueller Gameplay-Kanon](World_Vision_Consolidated.md#current-decisions-and-precedence) · [Energiegrundlagen](Energy_Systems.md) · [Freigegebene Entscheidungen](World_Vision_Consolidated.md#approved-decisions)

Ausdrückliche Klarstellungen der World Vision ersetzen ältere widersprechende Varianten dieses Grundlagenpapiers. Unabhängige Grundlagen wie 1 g, der 24-Stunden-Sonnentag, Jahreszeiten, Kleidung, Tauchen und Höhenanpassung bleiben erhalten. Die Texte beschreiben Designabsichten und bestätigen keine Laufzeitimplementierung oder gemessenen Budgets.

## 1. Verbindliches Grundprinzip

Die Physik in **Worlds Yet Unseen (WYU)** soll **glaubwürdig, konsistent und realistisch wirken**, aber für **Performance und Spielbarkeit gezielt vereinfacht** werden. Wissenschaftliche Plausibilität ist eine Leitlinie, keine Verpflichtung zur vollständigen numerischen Simulation aller Prozesse.

- **Groundwork** stellt generische Simulationssysteme und Schnittstellen bereit.
- **WYU** legt planetare Inhalte, konkrete Werte, Gameplay-Auswirkungen und Balancing fest.
- Simulationstiefe darf von Relevanz und Nähe zum Spieler abhängen, ohne offensichtliche Widersprüche zu erzeugen.
- Umweltparameter sollen die Erkundung, den Basisbau, Fahrzeuge und später die Raumfahrt nachvollziehbar beeinflussen.
- Freie Voxel-Geländeveränderung und unterirdischer Bau müssen bei späteren technischen Konzepten berücksichtigt werden.
- Solarstürme folgen der vereinbarten Eskalation an Tag 30/60/90. Der erste schwache Sturm bringt ein Strahlungsrisiko ohne Elektronikstörung; spätere Stufen verstärken die Gefährdung. Das freie Siedeln und Erkunden bleibt möglich.

## 2. Startplanet: New Terra — vereinbarte Grundlagen

**Name:** New Terra ist gemäß [D5](World_Vision_Consolidated.md#approved-decisions), freigegeben am 19. November, der Arbeitstitel des Startplaneten. Die endgültige Benennung folgt einer gesonderten Entscheidung.

Der Startplanet ist grundsätzlich erdähnlich und in den üblichen, bewohnbaren Oberflächenregionen ohne künstliche Atemversorgung begehbar.

- **Oberflächengravitation:** Rund **1 g = 9,81 m/s²** unter typischen Oberflächenbedingungen, entsprechend der Erde. Bewegung, Springen und Fallen fühlen sich deshalb zunächst vertraut an. Die Schwerkraftrichtung zeigt zur Planetenmitte; mit wachsender Entfernung vom Planetenzentrum darf ihre Stärke plausibel abnehmen.
- **Tageslänge:** **24 Stunden planetare Ortszeit** je vollständigem Tag-Nacht-Zyklus (erdähnlicher Sonnentag). **Noch offen:** Wie viele Minuten oder Stunden realer Spielzeit einem solchen Tag entsprechen; die Zeitkompression wird später anhand von Gameplay, Erkundung und Performance abgestimmt. Die planetare Tageslänge und die Echtzeit-zu-Spielzeit-Skalierung sind getrennte Parameter.
- **Jahreszeiten:** New Terra besitzt einen jahreszeitlichen Zyklus mit regional unterschiedlichen Auswirkungen auf Tageslichtdauer, Temperatur, Wetter, Vegetation und Umwelt. Jahreszeiten entstehen plausibel aus planetarer Achsneigung und Umlauf um den Stern. **Frühling und Herbst sind grundsätzlich erdähnlich und eher mild. Der Winter ist klar erkennbar und erdähnlich, mit fallenden Temperaturen, Frost um bzw. unter 0 °C und Schneefall in passenden Klimaregionen. Der Sommer darf im Vergleich zur Erde etwas extremer ausfallen, insbesondere durch größere Hitze in entsprechenden Regionen.** Diese Ausprägungen gelten abhängig von Breitengrad, Höhenlage und Biom; nicht auf dem gesamten Planeten herrschen gleichzeitig Schnee oder Hitze. Konkrete Jahreslänge, Achsneigung, Temperaturgrenzen und Zeitkompression bleiben offen.
- **Atembare Grundatmosphäre:** Der Spieler benötigt bei normaler Erkundung an Land weder Atemmaske noch Sauerstofftank.
- **Unter Wasser:** Freies Atmen ist nicht möglich; Tauchzeit und später geeignete Atemtechnik bzw. Lebenserhaltung werden relevant.
- **Große Höhen:** Durch sinkenden Luftdruck nimmt auch der Sauerstoff-Partialdruck ab. Ab bestimmten Höhen können Atemprobleme auftreten; konkrete Schwellen und Spielmechaniken bleiben offen.
- **Regionaler Charakter:** Sauerstoffmangel ist auf solche physikalisch begründeten Bedingungen begrenzt und kein genereller Überlebenszwang im frühen Spiel.
- **Offen:** Konkreter Planetenradius und -masse (so aufeinander abzustimmen, dass ungefähr 1 g an der Oberfläche entsteht), Atmosphärenzusammensetzung, Zeitrafferfaktor des 24-Stunden-Tages und genaue Höhenstufen; keine willkürlichen Grenzwerte ohne spätere Abstimmung.

**Wichtige Unterscheidung:** Bei einer gut durchmischten Atmosphäre muss der Sauerstoff-*Anteil* mit der Höhe nicht deutlich abnehmen. Relevant für die Atmung ist vor allem der abnehmende **Partialdruck** infolge sinkenden Gesamtdrucks.

## 3. Vorgeschlagene Eigenschaften je Himmelskörper (noch nicht final)

| Gruppe | Mögliche Parameter | Beabsichtigte Wirkung |
| --- | --- | --- |
| Körper und Gravitation | Radius, Masse bzw. Gravitationsparameter, Rotationsdauer, Achsneigung | Schwerkraft, Sprung- und Fallverhalten, planetare Unterschiede, Tagesrhythmus |
| Atmosphäre | Vorhandensein, Druck, Dichteprofil, Zusammensetzung, Sauerstoff-Partialdruck, weitere Gase | Atmung, Luftwiderstand, Flugverhalten, Schutz- und Lebenserhaltungssysteme |
| Thermische Bedingungen | Basistemperatur, Tag-/Nacht-Schwankung, Höhen- und Breitengrad-Effekte | Spielerexposition, Maschinenbetrieb, Klima |
| Wasser und Oberflächen | Flüssigkeitsvorkommen und relevante lokale Oberflächenbedingungen | Umgebungen, Ressourcen, Auftrieb und mögliche Lebensräume |
| Strahlungsumgebung | Grundbelastung, planetarer Schutz, stellare Einflüsse | Spätere technische Schutzsysteme und langfristige Risiken |
| Bahnen und Astronomie | Umlaufparameter, Beleuchtung, Sternabstand soweit für Gameplay relevant | Jahreszeiten, Tageslicht, Himmelsansicht, Raumfahrtkontext |

**Fachliche Konsistenz:** Schwerkraft an der Oberfläche ergibt sich aus Masse und Radius und sollte nicht unabhängig davon beliebig konfiguriert werden. Für die Atembarkeit zählt nicht allein der Sauerstoff-Prozentanteil, sondern insbesondere sein Partialdruck im Zusammenhang mit dem Gesamtdruck.

## 4. Vorgeschlagene örtlich und zeitlich variable Bedingungen (noch nicht final)

- Temperatur, Wind, Niederschlag, Feuchte, Nebel und Wolken.
- Lokaler Luftdruck und Luftdichte, insbesondere abhängig von der Höhe.
- Unterschiede durch Biome, Topografie, Wasserflächen, Tageszeit und **auf New Terra verbindlich vorhandene Jahreszeiten**.
- Gewöhnliche Stürme und Unwetter bleiben vom festgelegten stellaren 30-/60-/90-Tage-Zyklus getrennt.
- Lokale Auswirkungen auf Sicht, Bewegung, Bau, Energiebedarf und Technik.

## 5. Temperatur und Spielerwohlbefinden — abgestimmte Grundlagen

Hitze und Kälte sollen für den Spieler **spürbare, nachvollziehbare körperliche Folgen** haben, ohne dass bloß normales Sommerwetter automatisch schwerwiegende Gesundheitsschäden auslöst.

- **Hohe Temperaturen:** Ungeeignete, zu warme Kleidung und direkte Sonneneinstrahlung erhöhen die Hitzebelastung. Die World Vision sieht keinen eigenen Durstwert vor. Die frühere Durstbeschreibung ist dadurch überholt.
- **Niedrige Temperaturen:** Bei längerer oder starker Kälteeinwirkung besteht ein Risiko für Unterkühlung. Geeignete Kleidung und Schutzräume sollen vorbeugen.
- **Kleidung und Umgebung:** Temperatur, Wetter, Sonnenexposition und die gewählte Kleidung sollen gemeinsam berücksichtigt werden; passende Ausrüstung und Verhalten helfen dem Spieler.
- **Gesundheit:** Folgen sollen grundsätzlich abgestuft sein und von der tatsächlichen Belastung abhängen; das Ausmaß unmittelbarer Gesundheitsschäden, konkrete Statuswerte und Warnsignale bleiben zur späteren Abstimmung offen.
- **Technische Umsetzung:** Eine performancebewusste, nachvollziehbare Näherung reicht aus; es ist keine vollständige Simulation menschlicher Thermoregulation erforderlich.

**Startwerte vom 30. Dezember 2026:** Lufttemperatur, Körperwärme, Schaden und Erholung stehen in der [World Vision](World_Vision_Consolidated.md#survival-and-medical-care). **Noch offen** sind Auswirkungen auf Ausdauer, konkrete Abnahmegrenzen und Temperatureffekte auf Ressourcen/Maschinen.

## 6. Kleidung und persönliche Schutzausrüstung — qualitative Grundlagen

**Verbindlich: Freies modulares Kleidungssystem.** Der Spieler kann einzelne Kleidungsstücke unabhängig voneinander kombinieren, statt ausschließlich komplette Outfits auszurüsten. Beispiele für mögliche Kategorien sind Oberteile, Hosen, Jacken, Schuhe, Handschuhe und Kopfbedeckungen; die endgültige Slot- und Teileliste bleibt offen.

Kleidungsstücke erhalten zunächst **qualitativ beschriebene Eigenschaften statt fest definierter Schutzstufen, Punkte oder Prozentwerte**:

- **Wärmeisolierung:** Wärmende Kleidung hilft bei Kälte, kann bei Hitze aber nachteilig sein.
- **Atmungsaktivität:** Luftige Kleidung unterstützt die Wärmeabgabe bei höheren Temperaturen.
- **Wetter- und Nässeschutz:** Geeignete Kleidung schützt vor Nässe und Kälte und beeinflusst das Risiko auszukühlen. Wind beeinflusst die Windgeneratoren; ein eigener direkter Wind-Gesundheitseffekt ist nicht vorgesehen.
- **Sonnenschutz:** Bedeckende oder dafür geeignete Kleidung vermindert die Belastung durch direkte Sonneneinstrahlung.
- **Kontextabhängige Wirkung:** Die Eignung ergibt sich aus Wetter, Temperatur, Aktivität und der Kombination der getragenen Teile; es gibt nicht zwingend ein universell „bestes“ Outfit.
- **Spätere Spezialausrüstung:** Atemmasken, Sauerstoffversorgung, Schutzanzüge und Raumanzüge ergänzen das Grundsystem für anspruchsvollere Umgebungen. Ihre konkrete Funktionsweise bleibt offen.

**Bewusst offen:** Anzahl und Art der Kleidungsslots, numerische Schutzwerte, Qualitäts- und Seltenheitsstufen, Materialwerte, Crafting und konkrete UI. Gewicht-/Volumenwerte und die Zuordnung getragener Kleidung/Ausrüstung werden mit [Inventar #75](https://github.com/DaveBeusing/wyu/issues/75) festgelegt. Werkzeuge und Waffen zählen gemäß World Vision zum getragenen Gewicht. D1/D2 legen die Überlastberechnung und die 120%-Aufnahmegrenze fest; Kapazitäten, Einheiten, Rundung und genaue Bewegungskurve bleiben offen. Routinemäßiger Verschleiß ist ausgeschlossen.

## 7. Sauerstoff und Tauchen auf New Terra — abgestimmte Grundlagen

**Sauerstoff ist eine begrenzte, speicherbare und transportierbare Ressource.** Für das normale Atmen in den bewohnbaren Oberflächenregionen von New Terra ist keine künstliche Versorgung erforderlich. Bei Tauchgängen und in weiteren Umgebungen ohne ausreichend atembare Luft ist dagegen eine begrenzte Atemgasversorgung relevant. Eine spätere eigene Erzeugung und Befüllung ist als technologische Entwicklungsrichtung vorgesehen; konkrete Herstellungswege sind offen.

**Verbindlich für das Tauchen:**

- Freitauchen ist zu Spielbeginn grundsätzlich möglich und durch das Anhalten des Atems begrenzt.
- **Zeitpunkt der Tauchausrüstung:** Professionelle oder improvisierte Atem- und Tauchausrüstung ist **nicht** als frühe Einstiegstechnologie vorgesehen. Unterwassererkundung soll erst mit **fortgeschrittenem Technologie-Fortschritt** systematisch möglich werden, da sie am Spielanfang kein primäres Ziel ist.
- Spätere Tauchausrüstung ermöglicht längere Aufenthalte unter Wasser; Versorgungsvorräte sind endlich.
- **Steigender Wasserdruck begrenzt die erreichbare Tiefe.** Je tiefer der Spieler taucht, desto anspruchsvollere geeignete Ausrüstung bzw. druckgeschützte Fahrzeuge werden benötigt.
- Fortgeschrittene Unterwassererkundung mit Fahrzeugen und möglicherweise Unterwasserbasen ist eine Entwicklungsrichtung, aber noch nicht technisch spezifiziert.
- Auftrieb, Wasserwiderstand, Sicht und hydrostatischer Druck sollen plausibel wirken, ohne eine vollständige Fluid- oder Tauchmedizin-Simulation vorauszusetzen.
- **Atemgas und Druckschutz sind getrennte Anforderungen:** Ein größerer Tank allein beseitigt nicht die Gefahren hoher Tauchtiefe. Welche Atemgasmischungen und Drucksysteme genutzt werden, wird später festgelegt.

**Bewusst offen:** Tauchzeit, Tiefenlimits, Verbrauchsraten, Druckschadensmodell, Dekompression, Atemgasmischungen, Tankvolumen, Ausrüstungsstufen und konkrete Bau-/Fahrzeuganforderungen. Es gelten noch keine Zahlenwerte.

## 8. Höhenphysik und Akklimatisierung auf New Terra — abgestimmte Grundlagen

Die Auswirkungen großer Höhen orientieren sich grundsätzlich an erdähnlicher Physiologie und einer plausiblen Atmosphäre: Mit der Höhe sinkt der Gesamtdruck und damit der Sauerstoff-Partialdruck. Der Sauerstoffanteil in Prozent muss dabei nicht abnehmen.

- **Normale Höhenlagen:** Im Regelfall keine Einschränkungen und keine zusätzliche Atemtechnik nötig.
- **Hochgebirge:** Die dünnere Luft kann bei Belastung zu schnellerer Ermüdung und langsamerer Erholung führen.
- **Extreme Höhenlagen:** Sauerstoffmangel kann zunehmend gefährlich werden; geeignete zusätzliche Sauerstoffversorgung kann notwendig sein.
- **Fließende Übergänge:** Die Effekte ergeben sich graduell aus Umweltbedingungen, Belastung und individueller Gewöhnung, statt aus einer abrupten unsichtbaren Höhenbarriere.
- **Akklimatisierung ist ausdrücklich vorgesehen:** Der Spieler kann sich bei längerem bzw. schrittweisem Aufenthalt an große Höhen anpassen und dadurch bestimmte Belastungen besser verkraften. Die Anpassung macht Sauerstoffmangel nicht beliebig kompensierbar und hebt die physikalischen Grenzen nicht auf.
- **Getrennte Umwelteinflüsse:** Temperatur, Nässe und Sonnenexposition werden getrennt von der Sauerstoffverfügbarkeit betrachtet. Die Windvariation beeinflusst Windgeneratoren und begründet keinen direkten zusätzlichen Gesundheitseffekt.
- **Performance:** Die Auswirkungen sollen über ein nachvollziehbares vereinfachtes Zustandsmodell abgebildet werden, nicht über eine vollständige medizinische Simulation.

**Bewusst offen:** Exakte Höhenbereiche, Luftdruckkurve, Stärke und Dauer der Akklimatisierung, möglicher Rückgang bei Aufenthalt in tieferen Lagen, Symptome, UI-Hinweise und konkrete Leistungs- bzw. Gesundheitseffekte.

## 9. Aktive Lebenserhaltung in Raumschiffen und Raumstationen — abgestimmte Grundlagen

**Verbindliche Designentscheidung:** Vom Spieler als druckbeaufschlagt ausgewählte Abteile besitzen **aktive Lebenserhaltung**. Ein so genutzter Innenraum benötigt Atemluft, Kabinendruck und Energie. Offene Außenkonstruktionen bleiben erlaubt; das gesamte Schiff muss nicht luftdicht sein.

- **Atemluft:** Eine begrenzte Versorgung mit atembarem Gas ist erforderlich; Sauerstoff kann gespeichert und transportiert werden (siehe Abschnitt 7).
- **Druck:** Atembarkeit und ausreichender Umgebungsdruck sind getrennte Bedingungen. Ein Sauerstofftank allein macht einen drucklosen Raum nicht bewohnbar.
- **Energie:** Die aktiven Lebenserhaltungssysteme benötigen Energie. Ausfälle sollen grundsätzlich relevante Folgen haben; Zeitverlauf und Notfallreserven sind noch offen.
- **Technische Systeme als Spielmechanik:** Versorgung, Überwachung, Nachfüllen und langfristiger Betrieb sollen Teil des späteren technischen Fortschritts werden.
- **Spielerinformation und Steuerung:** Kritische Versorgungszustände, etwa fehlender Sauerstoff, sollen für den Spieler im HUD erkennbar sein. Später sind eigene technische Steuerungsabläufe und Schaltkreise als mögliche Umsetzung für Überwachung und Automatisierung vorgesehen; die konkreten Regeln gehören in ein separates Systemkonzept.
- **Modularer Bau und Druckzonen:** Relevante Block-/Türänderungen lösen eine Prüfung der gewählten Abteile aus. Druck wird je Abteil bilanziert. Die konkrete Erkennung, Abdichtung sowie Tür-/Luftschleusenregeln werden im Konstruktionskonzept ausgearbeitet.
- **Druckverlust bei Beschädigung:** Sowohl schleichender als auch schneller oder plötzlicher Druckverlust soll grundsätzlich möglich sein. Welcher Verlauf eintritt, hängt insbesondere von Größe und Art der Öffnung, Beschädigung und betroffenen Druckzone ab. **Keine pauschale Vorgabe „immer schleichend“ oder „immer abrupt“.** Leckberechnung, Schadensmodell, Druckausgleich und Reaktion modular gebauter Schiffsräume werden erst im späteren Konstruktions- und Physikkonzept festgelegt.
- **Geschlossene Basen:** Die Übertragung der Lebenserhaltung auf luftdichte planetare Räume und Unterwasseranlagen ist als spätere Ausarbeitung vorgesehen; konkrete Regeln sind offen.
- **Performance:** Die Simulation darf mit Zuständen und Bilanzen für abgeschlossene Bereiche arbeiten; eine vollständige Partikelsimulation der Luft in jedem Raum ist nicht erforderlich.

**Vorgeschlagene, noch nicht festgelegte Vertiefungen:** Luftaufbereitung und CO₂-Entfernung, Leckagen und Druckverlust, Luftschleusen, thermische Regelung, Reserven und Notversorgung, zusammenhängende bzw. getrennte Raumvolumina.

**Bewusst offen:** Exakte Sauerstoff- und Energieverbräuche, Druckschwellen, Luftgemische, Komponenten, Bauvorschriften, Ausfallverhalten, technische Implementierung und detaillierte Regeln für Basen.

## 10. Luftaufbereitung und Ressourcenkreislauf — abgestimmte Grundlagen

**Verbindliche Designentscheidung: Die Lebenserhaltung verwendet einen weitgehend geschlossenen, aber niemals vollkommen verlustfreien Ressourcenkreislauf.** Atemluft und geeignete Ressourcen sollen wiederaufbereitet werden können, wodurch lang andauernder Betrieb von Raumschiffen und Stationen möglich wird. Dennoch bleiben Nachschub und Energie notwendig. Verbrauchtstoffe nachzufüllen ist von manueller Reparatur nach Beschädigung zu unterscheiden.

- **Sauerstoff:** Er ist eine begrenzte Ressource. Technische Systeme können Atemsauerstoff bereitstellen bzw. wiedergewinnen; eine vollständige Rückgewinnung ohne externe Stoff- oder Energiezufuhr wird nicht vorausgesetzt.
- **CO₂-Management:** In geschlossenen bewohnten Bereichen muss ausgeatmetes Kohlendioxid kontrolliert entfernt oder durch geeignete Prozesse weiterverarbeitet werden.
- **Wasser- und weitere Stoffkreisläufe:** Ein Recycling dieser Ressourcen ist eine passende technische Entwicklungsrichtung. Konkrete Prozesse werden später definiert.
- **Unvollständige Rückgewinnung:** Verluste und mögliche Verbrauchsmaterialien erfordern Nachfüllen. Der Beschluss vom 15. November schließt routinemäßige Abnutzung und periodische Wartung unbeschädigter Komponenten aus.
- **Energiebedarf:** Aufbereitung, Umwälzung und Versorgung benötigen weiterhin Energie; auch ein weitgehend geschlossener Stoffkreislauf ist kein energiefreies System.
- **Performance:** Abstrakte Ressourcen- und Stoffbilanzen je relevantem, abgeschlossenem Bereich genügen zunächst; detaillierte chemische und strömungsmechanische Simulationen sind nicht gefordert.

**Noch offen:** Konkrete Herstellungs- und Recyclingprozesse (etwa Elektrolyse), Wirkungsgrade, Stofflisten, Verbrauchs- und Verlustmengen, Tankgrößen und Störfallmodelle.

## 11. Strahlungsschutz und Solarstürme

**Verbindliche Grundlage:** Der Startplanet hat unter normalen Bedingungen einen erdähnlichen Schutz durch Atmosphäre und Magnetfeldeinfluss. Gewöhnliche Strahlung an der bewohnbaren Oberfläche bildet zunächst kein ständiges Überlebensrisiko.

| Ereignis | Zeitpunkt | Festgelegte Wirkung |
| --- | --- | --- |
| Schwach | Tag 30 | Strahlungsrisiko ohne Elektronikstörung |
| Mittel | Tag 60 | Vorübergehende Maschinen-/Funkprobleme |
| Extrem | Tag 90, danach jeder dritte Sturm | Exponierte aktive Systeme werden vorübergehend unterbrochen; Batterien behalten Ladung und werden nicht zerstört |

Ein Sturm tritt alle **30 Spieltage** auf. Jedes Ereignis umfasst einen Sturmtag und einen Abklingtag. Polarlichter in den **zwei vorhergehenden Nächten** warnen mit zur Stärke passender Intensität. Der Echtzeitfaktor des Spieltages bleibt offen.

Geeignete geschlossene Felsdeckung/unterirdische Basen schützen Menschen und Technik. Bei gebauten Schutzhüllen entscheidet das Material über die Strahlungsabschirmung; gewöhnliches Holz genügt dafür nicht. Vorbereitung durch Bau und Ressourcen erhält die Freiheit, auf dem Planeten zu bleiben. Lokale Prognosegeräte benötigen funktionsfähige Energie/Ausrüstung und arbeiten unabhängig von Funk. Detaillierte Schutzwerte und Störungsmodelle bleiben offen.

**Historischer Stand vom 7. November.** Die damalige Einordnung als ausschließlich spätes Thema und der nur vorgeschlagene 30-Tage-Timer werden durch den ausdrücklichen Verlauf der konsolidierten World Vision ersetzt. Spieler-, Technik- und Umweltfolgen werden innerhalb dieses Verlaufs ausgearbeitet.

## 12. Performance-Leitlinie

Die **Daten eines Himmelskörpers** bilden die stabile Ausgangslage. **Lokale Bedingungen** werden bei Bedarf für eine Region, eine Position oder ein aktives Objekt abgeleitet. Nicht jede entfernte Region benötigt in jedem Simulationsschritt eine hochaufgelöste Berechnung.

Mögliche technische Richtungen (zu prüfen, noch keine Architekturentscheidung):
- Parameter-/Feldmodelle statt vollständiger globaler Strömungs- und Atmosphärenphysik.
- Höhere Simulationsauflösung nur in aktuell relevanten Bereichen.
- Vereinfachte gravitative Modelle für das übliche Gameplay; aufwendigere Orbitalmodelle nur dort, wo es tatsächlich nötig ist.
- Statische Gebäude folgen der beschlossenen Regel ohne Einsturzsimulation. Verbundene bewegte Konstruktionen werden als aggregierte Starrkörper mit Masse, Schwerpunkt, Trägheit und realen Kräften/Drehmomenten behandelt. Änderungen aktualisieren betroffene Masseigenschaften. Kollision, abtrennbare Teile und Gelenke benötigen eigene Verträge und Messungen.
- Kontinuierlich wirkende Übergänge zwischen Oberfläche, Atmosphäre und Weltraum ohne notwendigen Anspruch auf vollständige Mehrkörper-Himmelsmechanik.

## 13. Offene Entscheidungen

1. Welche genauen Höhenbereiche, Auswirkungen und Akklimatisierungszeiten gelten auf New Terra, und welche Tauchzeiten, Tiefengrenzen, Atemgas- und Druckschutzausrüstungen werden später definiert?
2. Welche physikalischen Eigenschaften sollen tatsächlich von Planet zu Planet variieren und welche nur lokal?
3. Welche Kollisionsmodelle, numerischen Verfahren und Messgrenzen konkretisieren die beschlossenen aggregierten Starrkörper? Ein später erforschter, stromverbrauchender Flugcomputer stabilisiert nur innerhalb der verfügbaren Aktuatorleistung; exakte Regelung und Schubzuordnung bleiben offen.
4. Welche abgestuften Expositions-/Schadenskurven konkretisieren Temperatur, Sauerstoff, Druck und Strahlung bei den bekannten Richtwerten?
5. Wie werden aktive Lebenserhaltung und der beschlossene, nicht verlustfreie Recyclingkreislauf konkret umgesetzt (Luftaufbereitung, Verluste, Nachschub, Energie, Notfallbetrieb)? Wie werden modulare Druckzonen, Öffnungen, Leckgrößen und schleichender bzw. schneller Druckverlust später im Konstruktionssystem berechnet?
6. Wie schnell sollen die festgelegten 24 planetaren Stunden in Echtzeit vergehen (Spielzeitfaktor)?
7. Wie lang ist ein New-Terra-Jahr, welche konkreten Temperatur-/Wettergrenzen gelten regional und wie schnell laufen die Jahreszeiten in Echtzeit ab?
8. Wie werden die qualitativ beschriebenen Kleidungseigenschaften später in Ausrüstungsslots, Werte, Darstellung und Balancing überführt?
9. Welche Geräte-, Expositions- und Schutzmodelle setzen die festgelegte Sturmfolge und ihre Vorwarnung um? Weitere Balancingwerte und Anforderungen an spätere Schutztechnik bleiben im Konstruktions-/Technologiebaum offen.
10. Welche Simulationsbudgets, Genauigkeiten und Skalierungsgrenzen werden erst nach Prototypen festgelegt?

**Abgrenzung:** Die Oberflächengravitation von rund 1 g, der 24-Stunden-Sonnentag und die ausdrücklichen Zahlen-/Zeitvorgaben der World Vision gelten im jeweiligen Designumfang. Weitere Planetparameter und deren technische Abnahme bleiben offen. Dieses Dokument legt weder eine vollständige Liste aller Himmelskörper noch eine endgültige Simulationsarchitektur fest. Die Vorschläge werden schrittweise mit dem Spielkonzept abgestimmt.
