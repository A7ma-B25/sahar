# تجهيز ملفّي هيرمز للبحث (sahar-research وsahar-research-local)

لمرة وحدة، عالابتوب تبع صاحب المشروع، قبل ما سحر 0.27.0 تبعت أول سؤال بحث لهيرمز (المواصفات §6 و§7.1).
Claude بيعمل الخطوات عن طريق الباب، **كل أمر بموافقة صريحة منو، أمر أمر**. وإنت يا Claude، قبل كل أمر: قلّو شو رح تشغّل وليش، وانتظر «إي».

## قواعد ما بتتغيّر
- **ما في مفتاح بالشات أبداً.** لا بتطلبو، ولا بتقبلو لو حطّو، ولا بتقراه من ملف وتطبعو. المفاتيح بيلصقها هو بإيدو بـ
  الإعدادات ← «العقل أونلاين» ← «هيرمز» ← خانة المفتاح (بتنحفظ مشفّرة، وبتنمسح من الخانة بعد الإرسال). صفحة «شغلي» بتطلع
  بالقائمة الجانبية بس بعد ما ينحفظ أول مفتاح.
- **لكل ملف مفتاح API خاص فيه، ومو مفتاح هيرمز الأساسي أبداً.** هيرمز بيرفض المفتاح الأساسي على `/p/<profile>/` (401)، والملف
  يلي ما إلو مفتاح ما بينوصلّو أبداً.
- **الحذف ممنوع.** ما بتحذف ملف ولا ملف هيرمز ولا إعداد. التراجع بيعملو هو بإيدو (آخر الصفحة).
- **ما بتشغّل `config show` (ولا `config list` ولا `cat`/`type` لـ `.env` أو `config.yaml`) على ملفّي هيرمز أبداً:** ممكن يطبعوا مفاتيح
  (مفتاح الـ API، مفتاح الموديل، مفتاح الوصلة) بمخرجاتك. التحقق بقراية **مفتاح مفتاح، غير سرّي بس** (`config get <المفتاح>`)،
  بعد ما تتأكد بـ `--help` إنو `config get` موجود بنسختو. إذا ما في قراية موجّهة، هو بيفحص بنفسو وبيقرا لنا السطور غير السرّية بس.
- **ولا مفتاح بسطر أمر.** ما بيتكتب `config set ... <مفتاح>` (بيضل بتاريخ PowerShell). المفاتيح بيلصقها هو بمحرّر (Notepad) بملف
  `.env` أو `config.yaml` تبع الملف، أو بخانة إعدادات سحر، وأي إدخال مفتاح بالطرفية بيكون مخفي: `Read-Host -AsSecureString`
  (بيشتغل على Windows PowerShell 5.1 تبع الويندوز وعلى pwsh 7، شوف 4.3؛ خيار الإخفاء الجديد تبع pwsh 7 ما بيشتغل على 5.1).
- **أوامر القراية أولاً.** أي أمر بيغيّر شي (إنشاء، `config set`، إعادة تشغيل) بيجي بعد ما شفنا الحالة الحالية.
- لا بتعدّل غير ملفّي `sahar-research` و`sahar-research-local`. ما بتلمس ملف هيرمز الأساسي ولا ملفات تانية.
- إذا أي أمر طلع غير يلي هون (صيغة مختلفة بنسختو)، وقّف، شوف `--help` للأمر، وقلّو شو لقيت قبل ما تكمّل.

## الحقائق يلي مبنية عليها (اتأكدت بالكود وبالمواصفات)
- هيرمز Agent v0.23.5، خادم الـ API على `127.0.0.1:8642`. الصحة على جذر البوابة: `GET /health`.
- الملفّين: `sahar-research` (أونلاين، موديلو سلسلة هيرمز الحالية Nemotron ثم Gemma) و`sahar-research-local` (عقلها المحلي الكبير
  عن طريق وصلتها `127.0.0.1:8650`).
- مسار كل ملف: `/p/<profile>/`. حسب توثيق هيرمز (صفحة API Server): هالمسارات **بس** إذا `gateway.multiplex_profiles` مفعّل،
  وكل ملف مسمّى لازم يكون إلو `API_SERVER_KEY` **خاص فيه** بـ `~/.hermes/profiles/<profile>/.env`
  (`~/.hermes/profiles/sahar-research/.env` و`~/.hermes/profiles/sahar-research-local/.env`). المفتاح الأساسي مرفوض عليهم (401)،
  وملف بلا مفتاح ما بينوصلّو.
- الفحص الثابت (بالكود، ما حدا بيعدّلو) قبل كل مهمة، وكمان لما تنحفظ مفتاح ولما يكبس «افحص هلق»: `/health` ok، ثم
  `GET /p/<profile>/v1/capabilities` وفيها `features.run_submission` و`run_status` و`run_events_sse` و`run_stop` كلها `true`، ثم أدوات
  الملف `GET /p/<profile>/v1/toolsets` (قائمة مجموعات، ولكل وحدة `enabled`؛ سحر بتعدّ بس المجموعات المفعّلة) **جزء من
  {web_search, web_extract} وما تكون فاضية**. أي أداة زيادة = سحر بترفض تشغّل الملف. النتيجة بتنحفظ **لكل ملف لحالو**.
- مفتاح الوصلة المحلية محفوظ بصندوق `relay` (`%LocalAppData%\Sahar\relay`، مشفّر بـ DPAPI).

## الخطوة 0: قراية بس (ما بتغيّر شي)
| # | الأمر | شو بنتوقّع |
|---|---|---|
| 0.0 | `$PSVersionTable.PSVersion` | رقم نسخة PowerShell (5.1 تبع الويندوز أو 7.x). أوامر 4.3 مكتوبة لتشتغل على التنتين. |
| 0.1 | `Get-Command hermes -ErrorAction SilentlyContinue \| Select-Object -ExpandProperty Source` ثم `wsl.exe -l -v` | وين هيرمز: إذا طلع مسار ويندوز = **ويندوز مباشرة**. إذا ما طلع وهيرمز بتوزيعة بـ `wsl -l -v` (VERSION 2) = **WSL2**، وكل أوامر `hermes` بعدها بتنكتب جوّا التوزيعة (`wsl.exe -e hermes ...`) والمسار `~/.hermes` هو تبع التوزيعة. |
| 0.2 | (WSL2 بس) `Get-Content "$env:USERPROFILE\.wslconfig" -ErrorAction SilentlyContinue` | ملف إعدادات غير سرّي. إذا فيه `networkingMode=mirrored` تحت `[wsl2]` = mirrored. إذا ما في (الأساس NAT) شوف «WSL2 بوضع NAT» تحت. |
| 0.3 | `hermes --version` | `0.23.5`. غير هيك: وقّف وقلّو. |
| 0.4 | `hermes profile list` | بيبيّن ملفاتو. ما لازم يكون فيه `sahar-research` ولا `sahar-research-local` بعد (إذا في، منكمّل من خطوة 3 وما منعيد الإنشاء). |
| 0.5 | `hermes config get gateway.multiplex_profiles` (بعد ما `--help` يأكّد `config get`) | قيمة غير سرّية. لازم `true` لتشتغل مسارات `/p/<profile>/`. إذا `false` أو مو موجودة: الخطوة 0.7. |
| 0.6 | `curl.exe -s -o NUL -w "%{http_code}" http://127.0.0.1:8642/health` | `200`. غير هيك: هيرمز مو شغّال، هو بيشغّلو وبنرجع. |

**0.7 (بس إذا 0.5 ما طلعت `true`، وبموافقتو):** `hermes config set gateway.multiplex_profiles true` (بعد `config set --help`). ما في مفتاح
بهالأمر. البوابة بتقراه بإعادة التشغيل بالخطوة 3. بدون هالإعداد مسارات `/p/sahar-research/` ما بتنوجد وسحر ما بتوصل للملفات أبداً.

**WSL2 بوضع NAT:** سحر (ويندوز) بتوصل لهيرمز على `127.0.0.1:8642` عادةً (WSL بيحوّل localhost من الويندوز للتوزيعة)، بس **العكس لأ**:
جوّا WSL2 بوضع NAT، `127.0.0.1` هو التوزيعة نفسها، فالملف المحلي ما بيوصل لوصلة سحر على `127.0.0.1:8650` بالويندوز. خيارين، هو بيختار:
1. **mirrored networking** (ويندوز 11 22H2 أو أحدث): هو بيفتح `%USERPROFILE%\.wslconfig` بـ Notepad وبيحط تحت `[wsl2]` السطر
   `networkingMode=mirrored`، وبعدين (بموافقتو) `wsl.exe --shutdown` وبيرجع يشغّل هيرمز. بعدها `127.0.0.1:8650` بيوصل للويندوز.
2. **منأجّل الملف المحلي**: منعمل الأونلاين بس (خطوات 1–4) ومنترك الخطوات 5–6 لبعدين. المهام بتضل أونلاين، ولما تخلص حصة اليوم بتستنى لبكرا.

## الخطوة 1: إنشاء الملف الأونلاين
```
hermes profile create sahar-research
```
- هيرمز بينسخ موديل الملف الحالي ومفاتيح الموديلات (مو توكنات البوتات)، وهيك بيورث سلسلة Nemotron ثم Gemma.
- **التحقق:** `hermes profile list` لازم يبيّن `sahar-research`. وبعدين قراية موجّهة غير سرّية: `hermes -p sahar-research config get model.default` (إذا `config get` موجود، شوف `--help`). **مو `config show`.**

## الخطوة 2: ضبط الملف الأونلاين (أمر أمر، كل واحد بموافقة)
قبل أول أمر: `hermes -p sahar-research config set --help` لتتأكد من الصيغة (خصوصاً القوائم).

| # | الأمر | ليش |
|---|---|---|
| 2.1 | `hermes -p sahar-research config set platform_toolsets.api_server "[web]"` | أدوات خادم الـ API: مجموعة `web` بس (`web_search` و`web_extract`). |
| 2.2 | `hermes -p sahar-research config set memory.memory_enabled false` | بلا ذاكرة. |
| 2.3 | `hermes -p sahar-research config set memory.user_profile_enabled false` | بلا ملف مستخدم. |
| 2.4 | `hermes -p sahar-research config set agent.max_turns 12` | سقف الدورات (الأساس 90). |
| 2.5 | `hermes -p sahar-research config set web.search_backend ddgs` | DuckDuckGo، مجاني وبلا مفتاح، للبحث. |
| 2.6 | `hermes -p sahar-research config set web.extract_backend <المحرّك بلا مفتاح>` | قراية الصفحات. **قبل ما تشغّلو:** شوف خيارات نسختو (`--help` أو توثيق `web.extract_backend`) وقلّو شو الخيارات. **الأساس: محرّك بلا مفتاح (المواصفات §6).** إذا ما في ولا واحد، **وقّف واسألو**: إضافة محرّك بمفتاح (Firecrawl أو Tavily) قراره هو لحالو، ومفتاحو بيحطو هو بإيدو بمحرّر بـ `.env` تبع هيرمز بس، مو بالشات ولا بسطر أمر. |
- **إذا القائمة `[web]` ما انقبلت بـ `config set`:** بنعدّل `config.yaml` تبع الملف (المسار من `hermes -p sahar-research config path` إذا موجود وبيطبع مسار بس، أو هو بيقلنا وين) بعد ما تعرضلو الفرق بالحرف وبيقول «إي».
- **التحقق:** قراية موجّهة لكل قيمة غير سرّية، واحدة واحدة: `config get platform_toolsets.api_server` و`memory.memory_enabled` و`memory.user_profile_enabled`
  و`agent.max_turns` و`web.search_backend` و`web.extract_backend` (بعد ما `--help` يأكّد `config get`). **ما `config show`.** (الأدوات الفعلية بتنفحص بخطوة 4.)

## الخطوة 3: مفتاح الملف ببوابة هيرمز
- كل ملف مسمّى إلو `API_SERVER_KEY` **خاص فيه** بـ `.env` تبع الملف: `~/.hermes/profiles/sahar-research/.env` (بـ WSL2: جوّا
  التوزيعة). **مو مفتاح هيرمز الأساسي** (`~/.hermes/.env`): هاد مرفوض على `/p/sahar-research/` (401).
- **هو** بيفتح الملف بإيدو بمحرّر (Claude بيعطيه المسار بس، ما بيقراه)، وبيكتب سطر `API_SERVER_KEY=` مع قيمة عشوائية طويلة بيعملها
  هو بنفسو (مثلاً من مدير كلمات السر تبعو)، وبيحفظ. **نفس القيمة** بيلصقها بعدين بخانة سحر لهاد الملف (الخطوة 4).
- بعدها (بموافقة): `hermes gateway restart` لتقرا البوابة الإعدادات (`gateway.multiplex_profiles` كمان) والمفتاح الجديد.
- **التحقق:** `hermes -p sahar-research gateway status` (أو `curl.exe` عالـ `/health` متل 0.6) والبوابة شغّالة.

## الخطوة 4: المفتاح بسحر + الفحص
1. هو بيفتح: الإعدادات ← «العقل أونلاين» ← «هيرمز»، وبيلصق مفتاح `sahar-research` (نفس قيمة `API_SERVER_KEY` بـ `.env` تبع الملف)
   بخانة «مفتاح البحث الأونلاين» وبيكبس «احفظ». لازم تطلع «في مفتاح»، وصفحة «شغلي» بتطلع بالقائمة الجانبية.
2. **التحقق، الأساسي:** سحر بتفحص لحالها بعد الحفظ، و«آخر فحص للبحث الأونلاين» لازم يطلع «✔ كل شي تمام» (لإعادة الفحص: زر
   «افحص هلق»). هالفحص بيعمل `GET /health` ثم `GET /p/sahar-research/v1/capabilities` (`run_submission` و`run_status` و`run_events_sse`
   و`run_stop`) ثم `GET /p/sahar-research/v1/toolsets` ويتأكد إنو أدوات المجموعات المفعّلة بس `web_search` و`web_extract` وما هي فاضية.
   - «المفتاح مرفوض»: المفتاح بسحر مو نفس `API_SERVER_KEY` بـ `.env` تبع الملف، أو البوابة ما انعادت، أو هاد المفتاح الأساسي.
   - «هيرمز ما عنده البروفايل»: `gateway.multiplex_profiles` مو مفعّل (0.5/0.7) أو الملف ما انعمل.
3. **التحقق، بإيدو (اختياري، بيعرضلنا الأسماء بس):** بـ PowerShell تبعو هو (بيشتغل على 5.1 و7؛ المفتاح ما بيبيّن على الشاشة):
   ```
   $s = Read-Host "المفتاح" -AsSecureString
   $b = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)
   try {
     $k = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($b)
     Invoke-RestMethod -Uri http://127.0.0.1:8642/p/sahar-research/v1/toolsets -Headers @{ Authorization = "Bearer $k" } |
       ForEach-Object { "$($_.name) enabled=$($_.enabled): $($_.tools -join ', ')" }
   } finally {
     [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($b)
     Remove-Variable k, s -ErrorAction SilentlyContinue
   }
   ```
   النتيجة (أسماء مجموعات وأدوات بس) بيلصقها بالشات إذا بدو. **المجموعات يلي `enabled=True` لازم ما يكون فيها غير `web_search` و`web_extract`.**
   - أي أداة زيادة (memory، terminal، file، delegation…): وقّف، ما تكمّل، ارجع لخطوة 2 وشوف شو فعّل المجموعة.
   - فاضية: `platform_toolsets.api_server` ما انضبط، ارجع لـ 2.1.

## الخطوة 5: الملف المحلي
نفس خطوات 1 و2 بس باسم `sahar-research-local` (كل أمر بموافقة):
```
hermes profile create sahar-research-local
hermes -p sahar-research-local config set platform_toolsets.api_server "[web]"
hermes -p sahar-research-local config set memory.memory_enabled false
hermes -p sahar-research-local config set memory.user_profile_enabled false
hermes -p sahar-research-local config set agent.max_turns 12
hermes -p sahar-research-local config set web.search_backend ddgs
hermes -p sahar-research-local config set web.extract_backend <نفس المحرّك يلي بـ 2.6>
```
وبعدين الموديل: نقطة نهاية مخصّصة (`custom`) على وصلتها المحلية (قيم غير سرّية). الأسماء الدقيقة للمفاتيح بتتأكد بـ `--help` وبـ `config get` قبل التشغيل، **مو `config show`**:
```
hermes -p sahar-research-local config set model.provider custom
hermes -p sahar-research-local config set model.base_url http://127.0.0.1:8650/v1
hermes -p sahar-research-local config set model.default <اسم الموديل>
```
- `<اسم الموديل>`: الوصلة بتمرّر `/v1/models` وسيرفرها بيتجاهل الاسم تقريباً؛ الاسم المقترح `qwen3.6-35b-a3b`. إذا هيرمز اشتكى، بنشوفو من `/v1/models` (بيحتاج مفتاح الوصلة، فهو بيشغّلو بإيدو).
- **مفتاح الوصلة** (`%LocalAppData%\Sahar\relay`): **هو** بيلصقو بإيدو بإعدادات الملف المحلي عند هيرمز (`model.api_key` أو `.env` تبع الملف، حسب `--help`)، **بمحرّر (Notepad)، مو بأمر `config set`** (بيضل بتاريخ PowerShell).
  **ما بينعرض بالشات ولا بالسجلات، وClaude ما بيشوفو.**
  1. هو بيفتح: الإعدادات ← «العقل أونلاين» ← «هيرمز» ← زر **«انسخ مفتاح الوصلة المحلية»**. لازم تطلع «انتسخ، الصقه بإعدادات هيرمز خلال دقيقة».
     المفتاح بينسخ عالحافظة مباشرة من سحر، وبينمسح منها لحالو بعد 60 ثانية (إذا لسا عالحافظة).
  2. بنفس الدقيقة بيلصقو بإيدو (Ctrl+V) بمكان مفتاح الموديل للملف المحلي. Claude بيعطيه المسار بس، مو المفتاح.
  3. إذا فاتت الدقيقة: بيكبس الزر مرة تانية (نفس المفتاح، ما بيتغيّر).
  4. إذا الزر قال «ما قدرت افتح مفتاح الوصلة» أو «ما زبط النسخ»: بيجرّب بعد شوي ومرة تانية. إذا ضل، بيقلّنا ونوقف. (سحر بتعمل المفتاح لحالها إذا ما كان موجود، فهالخطوة بتزبط حتى قبل تنزيل الموديل الكبير.)
  5. **التحقق:** أول مهمة محلية فعلية (بعد ما ينزل الموديل الكبير وتخلص حصة الأونلاين)؛ الفحص الثابت بيزبط بدون المفتاح.
- مفتاح API تبع الملف المحلي نفسو بيتحط متل خطوة 3، **مفتاح تاني خاص فيه**، بـ `~/.hermes/profiles/sahar-research-local/.env` بإيدو
  (مو الأساسي ومو تبع `sahar-research`)، ثم `hermes gateway restart`.
- بـ WSL2 بوضع NAT ما في وصول لـ `127.0.0.1:8650`: شوف «WSL2 بوضع NAT» بالخطوة 0 قبل هالخطوة.
- **التحقق:** `hermes profile list` فيه الملف، و`config get model.provider` و`config get model.base_url` للملف المحلي بيبيّنوا `custom` و`http://127.0.0.1:8650/v1`.

## الخطوة 6: المفتاح المحلي بسحر + الفحص
1. هو بيلصق مفتاح `sahar-research-local` (نفس قيمة `API_SERVER_KEY` بـ `.env` تبعو) بخانة «مفتاح البحث بعقلي الكبير» ← «احفظ» ← «في مفتاح».
2. التحقق: «آخر فحص للبحث بعقلي الكبير» «✔ كل شي تمام» (كل ملف إلو نتيجتو؛ «افحص هلق» بيفحص كل ملف إلو مفتاح).
   وبإيدو (متل 4.3) بس المسار `/p/sahar-research-local/v1/toolsets`.
3. الفحص ما بيجرّب الموديل نفسو. الموديل المحلي بيتجرّب بأول مهمة محلية (الشرط: ملف الموديل الكبير منزّل وحصة الأونلاين خلصت).

## التراجع (هو بإيدو، مو Claude ولا سحر)
- أسرع شي: الإعدادات ← «العقل أونلاين» ← «هيرمز» ← زر الإيقاف. المهام بتوقف خلال ثانيتين وما بتبلّش غيرها.
- `gateway.multiplex_profiles` و`networkingMode=mirrored` بيرجّعهن هو بإيدو إذا بدو (`config set ... false` / يشيل السطر من `.wslconfig`).
- إذا بدو يشيل ملف: `hermes profile delete <اسم>` بيشغّلو هو بنفسو. Claude وسحر ما بيحذفوا.

## بعد ما يخلص التجهيز
- لازم «آخر فحص» «✔ كل شي تمام» للملفّين (السطرين، كل ملف لحالو). إذا أجّلنا الملف المحلي (WSL2 بوضع NAT)، بيكفي الأونلاين هلق.
- بعدها بتتجرّب 5 أسئلة بحث حقيقية (قاعدة التوقف بالمواصفات §1: إذا أقل من 4 طلعوا بخيارين موثّقين ✔ على الأقل، منوقف ومنعيد التفكير). وبتنكتب النتايج بسجل المهمة.
- **الحصة للتجربة:** كل سؤال أونلاين بيحجز 12 طلب من حصة اليوم (الأساس 25 = سؤالين باليوم). قبل التجربة هو بيرفع «كم طلب باليوم»
  بـ «العقل أونلاين» ← «هيرمز» لـ **50**. حتى مع 50، إذا كل سؤال صرف الـ 12 كلهن، الخامس بيسأل «بكرا؟»: يا منكمّلو تاني يوم، يا منوزّع
  الأسئلة الخمسة على يومين من الأول.
- سجل سحر بيكتب لكل مهمة عدد المصادر `verified` / `not-found` / `unreachable` (أرقام بس): كتير `unreachable` = صفحات مسكّرة
  بوجه البوتات أو بترميز ما بينقرا، مو اقتباسات غلط.
