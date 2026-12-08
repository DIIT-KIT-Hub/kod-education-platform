# Зразки підписів з Дії для тестів

Сервер має перевіряти кожен підпис, який уміє зробити Дія: кожен формат, тип, рівень і алгоритм. Тести
(`DiiaSampleTests`) беруть справжні підписи, зроблені один раз кваліфікованим ключем, і проганяють їх через ту саму
перевірку, що й сервер (бібліотека ІІТ і перелік довірених ЦСК). Без ключа такі підписи не зробити, тому їх робить
людина за цією інструкцією.

Підписи містять сертифікат підписувача (ім'я та РНОКПП), тому лишаються лише на комп'ютері, де їх зробили: тека
`signed/` не потрапляє в git, а на CI ці тести пропускаються.

## 1. Що пропонує Дія

Кабінет називає варіанти так само, як Дія («Виберіть, в якому форматі підписати документ»):

| Формат | «Тип підпису» | «Формат підпису» (рівень) |
| --- | --- | --- |
| XAdES (*.xml) | detached, enveloped | XAdES-B-LTA, XAdES-B-LT, XAdES-B-T, XAdES-B-B |
| PAdES (*.pdf) | — | PAdES-B-LTA, PAdES-B-LT, PAdES-B-T, PAdES-B-B |
| CAdES (*.p7s) | detached, enveloped | CAdES-X Long з повними даними ЦСК, CAdES-X Long, CAdES-C, CAdES-T, CAdES-BES |
| ASiC-E (рекомендовано) | CAdES, XAdES | рівні CAdES або XAdES, за обраним типом |
| ASiC-S | CAdES, XAdES | рівні CAdES або XAdES, за обраним типом |

«Алгоритм підпису»: «ДСТУ 4145 з ДСТУ 7564» (перший) і «ДСТУ 4145 з ГОСТ 34.311».

## 2. Що підписувати

Файли лежать у `tests/ODC.UnitTests/Modules/Documents/Fixtures/`:

- `sample.txt` — для CAdES, XAdES і ASiC-S;
- `sample.pdf` — для PAdES;
- `sample.txt` разом із `sample-2.txt` — для ASiC-E (обидва файли в один контейнер).

Не відкривайте й не редагуйте їх: підпис покриває саме ці байти. Підписуйте всюди тим самим ключем.

## 3. Куди і під якою назвою зберегти

Кожен підпис — у теку `tests/ODC.UnitTests/Modules/Documents/Fixtures/signed/` під назвою

```
<формат>_<тип>_<рівень>[_ГОСТ].<розширення, яке дала Дія>
```

- `<формат>`: `CAdES`, `XAdES`, `PAdES`, `ASiC-S`, `ASiC-E`;
- `<тип>`: `detached` або `enveloped` для CAdES і XAdES, `CAdES` або `XAdES` для ASiC, `-` для PAdES;
- `<рівень>`: назва з Дії до знака «–», без пробілів: `CAdES-BES`, `CAdES-T`, `CAdES-C`, `CAdES-XLong`, а для
  «CAdES-X Long … з повними даними ЦСК» — `CAdES-XLong-CSK`; `XAdES-B-B` … `XAdES-B-LTA`, `PAdES-B-B` … `PAdES-B-LTA`;
- `_ГОСТ` у кінці — лише якщо обрано «ДСТУ 4145 з ГОСТ 34.311».

## 4. Перелік підписів (26)

Скрізь, де не сказано інше, алгоритм — «ДСТУ 4145 з ДСТУ 7564».

| № | Формат | Файл | Тип | Формат підпису | Назва |
| --- | --- | --- | --- | --- | --- |
| 1 | CAdES | sample.txt | detached | CAdES-BES | `CAdES_detached_CAdES-BES.p7s` |
| 2 | CAdES | sample.txt | detached | CAdES-T | `CAdES_detached_CAdES-T.p7s` |
| 3 | CAdES | sample.txt | detached | CAdES-C | `CAdES_detached_CAdES-C.p7s` |
| 4 | CAdES | sample.txt | detached | CAdES-X Long – з повними даними для перевірки | `CAdES_detached_CAdES-XLong.p7s` |
| 5 | CAdES | sample.txt | detached | CAdES-X Long – з повними даними ЦСК для перевірки | `CAdES_detached_CAdES-XLong-CSK.p7s` |
| 6 | CAdES | sample.txt | enveloped | CAdES-BES | `CAdES_enveloped_CAdES-BES.p7s` |
| 7 | CAdES | sample.txt | detached | CAdES-BES, **ДСТУ 4145 з ГОСТ 34.311** | `CAdES_detached_CAdES-BES_ГОСТ.p7s` |
| 8 | XAdES | sample.txt | detached | XAdES-B-B | `XAdES_detached_XAdES-B-B.xml` |
| 9 | XAdES | sample.txt | detached | XAdES-B-T | `XAdES_detached_XAdES-B-T.xml` |
| 10 | XAdES | sample.txt | detached | XAdES-B-LT | `XAdES_detached_XAdES-B-LT.xml` |
| 11 | XAdES | sample.txt | detached | XAdES-B-LTA | `XAdES_detached_XAdES-B-LTA.xml` |
| 12 | XAdES | sample.txt | enveloped | XAdES-B-B | `XAdES_enveloped_XAdES-B-B.xml` |
| 13 | XAdES | sample.txt | detached | XAdES-B-B, **ДСТУ 4145 з ГОСТ 34.311** | `XAdES_detached_XAdES-B-B_ГОСТ.xml` |
| 14 | PAdES | sample.pdf | — | PAdES-B-B | `PAdES_-_PAdES-B-B.pdf` |
| 15 | PAdES | sample.pdf | — | PAdES-B-T | `PAdES_-_PAdES-B-T.pdf` |
| 16 | PAdES | sample.pdf | — | PAdES-B-LT | `PAdES_-_PAdES-B-LT.pdf` |
| 17 | PAdES | sample.pdf | — | PAdES-B-LTA | `PAdES_-_PAdES-B-LTA.pdf` |
| 18 | ASiC-S | sample.txt | CAdES | CAdES-BES | `ASiC-S_CAdES_CAdES-BES.asics` |
| 19 | ASiC-S | sample.txt | CAdES | CAdES-X Long – з повними даними ЦСК | `ASiC-S_CAdES_CAdES-XLong-CSK.asics` |
| 20 | ASiC-S | sample.txt | XAdES | XAdES-B-B | `ASiC-S_XAdES_XAdES-B-B.asics` |
| 21 | ASiC-S | sample.txt | XAdES | XAdES-B-LT | `ASiC-S_XAdES_XAdES-B-LT.asics` |
| 22 | ASiC-E | sample.txt + sample-2.txt | CAdES | CAdES-BES | `ASiC-E_CAdES_CAdES-BES.asice` |
| 23 | ASiC-E | sample.txt + sample-2.txt | CAdES | CAdES-X Long – з повними даними ЦСК | `ASiC-E_CAdES_CAdES-XLong-CSK.asice` |
| 24 | ASiC-E | sample.txt + sample-2.txt | XAdES | XAdES-B-B | `ASiC-E_XAdES_XAdES-B-B.asice` |
| 25 | ASiC-E | sample.txt + sample-2.txt | XAdES | XAdES-B-LT | `ASiC-E_XAdES_XAdES-B-LT.asice` |
| 26 | ASiC-E | sample.txt + sample-2.txt | XAdES | XAdES-B-LTA | `ASiC-E_XAdES_XAdES-B-LTA.asice` |

Рівні з позначкою часу (T, C, X Long, B-T, B-LT, B-LTA) Дія бере з сервера ЦСК, тож потрібен інтернет. Якщо Дія
відмовила на якомусь варіанті, запишіть, на якому і з яким повідомленням.

## 5. Що далі

Напишіть у чат, що все в теці. `DiiaSampleTests` знайде кожен файл за назвою, перевірить його як підпис власника
ключа і переконається, що той самий підпис відхиляється для інших байтів і для облікового запису з іншим РНОКПП.
Окремий тест покаже, яких із 26 назв ще бракує.
