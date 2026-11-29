سَحَر · Sahar — نسخة تجريبية 0.20.0 (ويندوز)
=============================================

شو الجديد بـ 0.20.0 — تصليحات من أول تجربة للأدوات 🔧
-------------------------------------------------
- التحديث من جوّا سحر صار يكمّل من محل ما وقف إذا النت ضعف أو قطع، بدل ما يرجع يحمّل من الصفر.
- الرسم والملف الصوتي صاروا يتجرّبو لحالهن بهدوء أول ما تشتغل، وكل ما تغيّر مفتاح Groq أو يرجع النت. ما عاد لازم تكبس «جرّب».
  التجربة ما بتبعت وصف ولا بترسم صورة.
- إذا طلبت رسمة أو ملف صوتي وهنن مو جاهزين، بتقلّك ليش بصراحة (متل «الرسم مو جاهز هلق، النت مقطوع؟») بدل ما تعمل حالها.
- تجربة الصوت صارت تقول الصح: إذا Groq ما قبل، بتشوف السبب. وإذا لازم تقبل شروط نموذج الصوت، صفحة «الأدوات» بتقلّك
  «لازم تقبل شروط نموذج الصوت مرة وحدة بموقع Groq» مع الرابط وزر بيفتحلك ياه.
- صارت تفهم «بدي ترسمي» و«ترسميلي» و«رسمة» و«صورة» لما تطلبها، و«قوليلي بصوتك»، وحكي عادي عن الصور بيضل حكي.
- إذا طلبت صورة تانية قبل ما يخلص وقت الانتظار تبع Pollinations، بتقلّك «لحظة، عم حضّر الرسمة…» وبتستنى هي وبعدين بترسم.
- «ارسميلي شكلك» صارت ترسم شكلها الحقيقي: الغيمة الصغيرة الفاتحة بالنجوم جواتها، والورقة الخضرا عراسها، والقمر الصغير حواليها.
- بعد الرسمة أو الملف الصوتي بتقلّك اللي صار فعلاً: «رسمتلك ياها 🎨» أو «عملتلك الملف الصوتي 🎙️».
- إذا أداة رجّعت غلط، بتقلّك اسم الأداة وإنو الغلط مكتوب بالكرت فوق.
- لما تحكي معها أونلاين بعد ما رسمت أو استعملت أداة، بتعرف إنو صار هيك (بس شو صار، مو شو بعتت ولا شو رجع).
- بطاقة السؤال صارت تكتب «text: اهلين يا صديقي» بالترتيب الصح، بالعربي والإنكليزي.
- شعار Pollinations الصغير على الصور بيضل: الخدمة المجانية بلا مفتاح ما فيها طريقة نشيلو، وسحر ما بتقصّ الصورة.

شو الجديد بـ 0.19.0 — الأدوات 🧰✨
-------------------------------------------------
- صار فيك تعطيها أدوات: صفحة جديدة بـ«إعداداتي» اسمها «الأدوات».
- بتضيف «رابط» لسيرفر MCP، أو «برنامج» ‎.exe‎ عجهازك. بتشوف كل أداة شو بتعمل ووصفها كامل قبل ما تشغّلها، وكلهن بيبلّشو مطفيين.
- لما تطلب منها شي بالمحادثة، بتسألك «بشغّل…؟» قبل ما تستعمل أي أداة. فيك تقلها «دايماً» من صفحة «الأدوات»، إلا الأدوات اللي بتمسح أو بتبعت باسمك أو بتتعامل بالمصاري: هدول بتسألك كل مرة.
- اللي بترجّعو الأداة بيطلع ببطاقة لحالو بالمحادثة، مكتوب عليه من وين إجا، وبعدين هي بتحكيلك شو فيه باختصار.
- إذا سيرفر غيّر وصف أداة من بعد ما وافقت، بتوقّفها وبتطلب موافقتك من جديد. وإذا البرنامج تغيّر، بيوقف لحتى توافق.
- كل برنامج بيشتغل لحالو: إذا علّق أو أكل ذاكرة كتير بيتوقّف، وبيتسكّر معها.
- «ارسميلي…»: بترسملك صورة (Pollinations، مجاناً وبلا مفتاح) وبتحطها بمجلد الصور «Sahar» مع زر «افتح المجلد».
- «اعمليلي ملف صوتي…»: بتعملّك ملف صوتي بصوت سعودي (Groq، بنفس المفتاح تبع «العقل أونلاين»، لحد ٢٠٠ حرف) مع زر تشغيل.
- لازم تكبس «جرّب» مرة وحدة للرسم وللصوت قبل ما تبلّش تستعملهن.
- لسا مو مدعوم: الفيديو، وبرامج Node وPython، والسيرفرات اللي بدها تسجيل دخول.
- السجل ما بيكتب أبداً شو بعتّ للأداة ولا شو رجّعت ولا أسماء الملفات.

شو الجديد بـ 0.18.0 — العقل الكبير 🧠🌙
-------------------------------------------------
- صار فيها تشتغل بعقل محلي كبير وأذكى بكتير: Qwen 3.6 (35B)، كلّو بجهازك وبلا نت.
- ما عليك غير تنزّل ملفّو من المتصفح (Qwen3.6-35B-A3B-Q4_K_M.gguf، حوالي ٢٠٫٥ غيغا) وتخلّيه بمجلد التنزيلات. هي بتلاقيه لحالها، بتتأكّد إنو سليم، وبتصير تفكّر فيه وبتخبّرك.
- بيلبق على جهاز فيه ٣٢ غيغا رام: جزء من العقل بيقعد عكرت الشاشة وجزء بالرام، وهي بتقسمو لحالها.
- أول تشغيل إلو بياخد وقت أطول (لحد كم دقيقة)، وأجوبتو أبطأ شوي من العقل الصغير بس أذكى.
- إذا ما اشتغل عجهازك بترجع للعقل الصغير لحالها وبتقلّك. وفيك ترجع بينهن من «النماذج».
- إذا الملف ناقص أو خربان ما بتستعملو وما بتمسحو، بتقلّك تنزّلو كمان مرة.

شو الجديد بـ 0.17.2 — العقل أونلاين ما عاد بيستعجل يقول «ما في نت» 🔌
-------------------------------------------------
- أول طلب أونلاين بياخد وقتو (خصوصاً مع VPN): صارت تستنى أكتر قبل ما تقول إنو ما ردّ، ولما تفتح نافذة المحادثة بتفتح الاتصال من قبل (بلا ما تصرف من طلبات اليوم).
- ما عادت تقول «ما في نت» إلا إذا ولا مزوّد قدرت توصلّو. إذا واحد بطّأ بتجرّب التاني، وبترجع للأونلاين لحالها بعد دقيقة.
- OpenRouter: النموذج المجاني صار Gemma 4 26B، وإذا كان مزحوم بتجرّب نموذج مجاني تاني مرة وحدة. وفي نماذج مجانية جديدة بالقائمة.
- القرآن: تشغيل السورة ما عاد يعلّق سحر ثواني.
- ما عادت تبطّئ البرامج التانية (خصوصاً مستكشف الملفات): شلنا مراقبة كانت تتفرّج على كل شباك بيطلع بالجهاز، وصارت حواسها أخف.
- «خبّيني ساعة» صارت توقّف حواسها وعقلها المحلي لحتى ترجع، وكل نشاط بتطفيه من الإعدادات بيوقف حاسّتو كمان.
- «ابعت سجلّي» صار فيه perf.txt: أرقام بس (قديش علّقت، وكلفة كل حاسة) لحتى نعرف إذا ضل في بطء.

شو الجديد بـ 0.17.1 — صفحة «العقل أونلاين» مرتّبة 🧹
-------------------------------------------------
- الكروت ما عادت لازقة ببعض: حالتها، «محلي فقط» و«قبل ما نبلّش» كل وحدة بمكانها متل باقي الصفحات.
- كل مزوّد صار سطر واحد مرتّب: رقمو، اسمو، المفتاح، وأسهم صغيرة لفوق/لتحت؛ وتحتو طلبات اليوم.
- أسماء النماذج والروابط والمفاتيح بتنكتب من الشمال لليمين، كاملة وما بتنقصّ من أولها.
- «مزوّد مخصّص (متقدّم)» صار مطوي لحتى تفتحو. و«جرّب عقلي» ما بيطلع إلا لما يكون في مفتاح.
- الشريط الجانبي صار يساع بالشباك العادي، فما بيطلع غير شريط تمرير واحد.

شو الجديد بـ 0.17.0 — عقل أونلاين للحكي 🌐
-------------------------------------------
- بنافذة المحادثة فيها تجاوبك من عقل أونلاين انت بتختارو (Groq أو OpenRouter، ببلاش)، أسرع وأذكى وبالطول اللي بدك: «اكتبلي…»، «اشرحلي…».
- كل شي بيعمل شي (مؤقت، موسيقى، صلاة، ألعاب، ملاحظات، حركاتها، حكيها من حالها) بيضل من عقلها المحلي بجهازك.
- صفحة جديدة بالإعدادات «العقل أونلاين»: المزوّد والنموذج، المفتاح (بيتقفل بجهازك، ولا بينكتب بالإعدادات ولا بالسجل)، «جرّب المفتاح»، الترتيب، وكم طلب باقي اليوم.
- «محلي فقط»: ولا كلمة بتطلع من جهازك. والشغلات الحساسة، المحادثات اللي صدّرتها، أسماء البرامج والأغاني وClaude Code ما بتطلع أبداً.
- كل جواب عليه علامة صغيرة «أونلاين» أو «محلي»، وزر بالمحادثة بيبدّل بيناتهن.
- إذا خلصت طلبات اليوم بتقلك مرة وحدة وبتكمّل من عقلها المحلي. وبتتذكّر آخر حكيكن حتى بعد ما تسكّرها.

شو الجديد بـ 0.16.0 — شكلها الجديد والحكي
-------------------------------------------
- كل اللستات والخانات البيضا راحت: السور والقرّاء، الحافظة، الصلاة، المؤقت، الملاحظة، المدينة والاسم صاروا لوح بلونها جنبها، فاتح وغامق.
- بالونها صار بلونها وبخط Rubik، بيسأل («إي» / «لا») وبيخيّر.
- صار في محل للحكي: نافذة متل واتساب، إنت عاليسار وهي عاليمين. الحكي محفوظ عندك بس ومقفول، وبينمسح لحالو بعد ٣٠ يوم، و«انسي كل شي» بيمسحو.
- قائمة أيقونتها صارت بلغة وحدة وبنفس شكلها، و«الدرج» بيفرجيك كل شي شغّال وكل شي صار.
- «شخصية سحر» بالإعدادات: بتقرا وبتعدّل شخصيتها، و«رجّعها للأصل».
- مشغّل القرآن: وقف وكمّل، ارجع وقدّم ١٠ ثواني، السورة يلي قبل والجاية، وبتكمّل من وين وقفت.
- الغميضة صارت لعب حقيقي: بتختبي ورا نافذة أو شريط المهام، وبتقلك «دافي» و«برد».

شو الجديد بـ 0.15.0 — أسرع، وبتسمع منيح، وفيك تبعتلنا سجلّها 🚀
-------------------------------------------------
- أسرع: كلامها بيطلع كلمة كلمة وهي عم تكتبو، وإذا طلبت شي (لعبة، حركة، مؤقت) بتبلّش فيه قبل ما تخلّص جوابها.
- «العبي مع الفراشة» صارت تلحق الفراشة مو «الحقني». وفيك تطلب منها كل حركاتها: القمر، رمي القمر، المشي عالشريط، الطيران، الرقص…
- المؤقت بالثواني كمان: «شغلي المؤقت 5 ثواني» = خمس ثواني (مو خمس دقايق)، و«ساعة» و«ساعتين» و«ربع ساعة».
- إذا سكّرت القائمة وهي عم تجاوب، جوابها بيكمّل بفقاعتها. وإذا لعبة أو حركة سكّرت القائمة، بتأكّدلك بكلمتين.
- «كتير» يعني متباعد: ما عادت تفكّر تحكي كل دقيقة. بين كل حكية وحكية ٢٠ دقيقة عالأقل، وحكيتين بالساعة بالأكتر، وما بتعيد نفس الموضوع.
- «دوّر على تحديث»: بتقلك بفقاعتها شو عم يصير خطوة خطوة (عم دوّر… / ما في جديد / عم نزّل N٪ / عم ثبّت…)، وإذا ما قدرت توصل لـ GitHub بتقلك ليش (مثلاً جرّب الـ VPN)، وبتعيد المحاولة لحالها.
- «ابعت سجلّي» (بقائمة أيقونتها وبـ «إعداداتي» ← عن سحر): ملف واحد عسطح المكتب فيه سجلّاتها بس — بلا أسامي ولا كتابة ولا أسماء ملفات. ابعتلنا ياه.
- «اسمح بتصويرها» (بالخصوصية وبقائمة أيقونتها، مطفي من حالو): إذا بدك تسجّل فيديو للشاشة وهي ظاهرة.
- السجل بيكتب كمية ذاكرة كرت الشاشة الحقيقية اللي عم ياخدها عقلها، ووين راح وقت كل جواب.
- بتحب الإيموجي متلك 😊 (مو بكل جملة).

شو الجديد بـ 0.14.1 — تصليحات بس، بلا أشيا جديدة 🛠️
-------------------------------------------------
- عقلها صار يجاوب: بـ 0.14.0 كان كل جواب «ما فهمت عليك منيح…» لأن النموذج كان يصرف كل كلماته عالتفكير. هلق التفكير مطفي وبتجاوبك.
- بتضل فوق كل شي: فوق النوافذ الكبيرة وفوق شريط المهام، حتى بعد ما تكبس عالشريط. بملء الشاشة الحقيقي بتختفي متل قبل.
- التعليقة تحتها: بس للأشيا الشغّالة والمهمة (Claude، أغنية شغّالة، مؤقت أو نسخ، تحذير طقس، بطارية ضعيفة، كاميرا أو مايك).
  طقس اليوم ووقت الشاشة والرف ما عادوا يضلّوا معلّقين؛ لاقيهن بكروتهن وبـ «إعداداتي».
- عقلها بيشتغل على كرت الشاشة الحقيقي (NVIDIA) مو على كرت الإنتل الصغير، والسجل بيكتب اسم الكرت والنموذج.
- تنزيل عقلها: إذا وقف النت بيكمّل لحالو («N٪ — بيكمّل لحالو») بلا ما تكبس شي.
- ما عاد في أخطاء بتنكتب بالسجل كل ثانية، وما عاد «إعداداتي» بيسأل كل لحظة؛ وأقل تعليق بشاشاتها.
- «حطيلي مؤقت ٥ دقايق» و«سجلي ملاحظة: …» صاروا فوريين.
- المثبّت بيمسح ملفات llama.cpp القديمة قبل الجديدة، وبيستنّى عقلها يطلع قبل ما يبدّل ملفاتو.

شو الجديد بـ 0.14.0 — مثبّت، إعداداتها، نشاطاتها، وعقلها 🌙
-------------------------------------------------
هالنسخة بتجمع كل شي اشتغلنا عليه من بعد 0.11: المثبّت والتحديثات، برنامج «إعداداتي»، «النشاطات»، و«عقلها».

📦 المثبّت والتحديثات
- صار في مثبّت: Sahar-Setup-0.20.0.exe. بتشغّلو مرة وحدة وخلص، بلا فك ضغط ولا صلاحيات أدمن.
  بيحطها بـ %LocalAppData%\Programs\Sahar، وبيحط «سحر» بقائمة ابدأ، وبيسألك إذا بدك ياها تشتغل مع الويندوز (معلّمة من حالها).
  بيثبّت معها برنامج الإعدادات وعقلها (Sahar.Mind.exe وملفات llama.cpp: Vulkan والمعالج). النموذج ما بيجي بالمثبّت:
  بتنزّلو من جوّاها لما تقلها (تحت).
- لما تطلع نسخة جديدة بتقلك بفقاعتها «في نسخة جديدة مني …، بدك ثبّتها؟» — «إي» أو «بعدين». أبداً ما بتحدّث حالها بلا «إي».
  «إي»: بتنزّلها وبتتأكد إنها منّا (توقيع رقمي) ونفس الملف بالضبط، وبيسكّرها المثبّت وبيرجّعها بعد ثواني.
  إذا ما زبط، بترجع متل ما كانت وبتقلك. «بعدين»: بتسألك بكرا. وبإيدك: كبسة يمين على أيقونتها ← «دوّر على تحديث».
- وقت التحديث أو التثبيت فوقها: إذا نافذة «إعداداتي» مفتوحة بتنحفظ وبتتسكّر لحالها، وإعداداتك وملاحظاتك وسجلّها بيضلّوا متل ما هنن.
- الإزالة: إعدادات الويندوز ← التطبيقات ← سَحَر ← إزالة. بتشيل كل ملفاتها وبرنامج الإعدادات وعقلها،
  وإذا كنت رابط Claude Code بتشيل الـ hooks تبعها من إعداداته (وإعداداتك التانية بتضل). بتسألك إذا بدك تمسح إعداداتها كمان (العادي «لا»).
- صار إلها أيقونة: وجّها 🌱 (قائمة ابدأ، جنب الساعة، «إعداداتي»، والتطبيقات).

⚙️ «إعداداتي»
- زر «إعداداتي» بقائمتها وبقائمة أيقونتها بيفتح نافذة هادية بألوانها، فاتحة أو غامقة متل الويندوز. كل تغيير بيتطبّق فوراً.
- الصفحات: سحورة (اسمك، شب ولا صبية، حجمها، نشاطها، شو بتعمل لحالها) · القائمة (شو بيطلع فيها واختصار الكيبورد) · الصلاة ·
  الاستماع · النشاطات · عقلي · النماذج · عنك · شو عملت اليوم · عام · الخصوصية («امسح كل شي عني») · عن سحر.
- إذا ملف إعداداتها خرب: ملاحظة هادية مع «نبلّش من جديد» (بتسألك «أكيد؟» أول، والملف الخربان بيضل على جنب .bad).
- بيحتاج "WebView2" من مايكروسوفت (موجود بويندوز 11 وبأغلب ويندوز 10). إذا مش موجود، زر «إعداداتي» ما بيطلع.

🏷️ «النشاطات»
- تعليقة صغيرة تحتها بخيط، فيها شي واحد بسطر: الأغنية، الطقس، Claude Code، الرف، النسخ، الصوت، البطارية، الكاميرا والمايك،
  «وإنت غايب»، ووقت الشاشة. عجلة الماوس فوقها بتقلّب، وكبسة عليها بتفتح كرتها (Esc بيسكّر).
- الموسيقى من أي برنامج (الكلمات مطفية من الأول، وبتسألك قبل ما تطلع على lrclib.net). الطقس مع تحذير مرة وحدة لكل موجة.
- Claude Code: «اربطها» من «النشاطات» — بتشوف شو عم يعمل، ولما يسألك إذن بتطلع «Claude ناطر جوابك» أول شي (الجواب من نافذة Claude نفسها).
- الرف: افلت ملفات عليها بتمسكهن. ملء الشاشة: بس الأشيا المهمة بتدق من فوق ٤ ثواني.

🌙 «عقلها» — بتفكّر من جوّا جهازك
- نموذج لغة على جهازك بلا نت (llama.cpp b12207 الرسمية). بيصحى أول ما تكتبلها، وبعد ٥ دقايق بلا حكي (دقيقة عالبطارية) بيطلع من الذاكرة.
- التنزيل بإذنك بس: من «النماذج» («نزّليه») أو لما تسألك بفقاعتها. بتقلك الحجم أول (Gemma 4 E4B ≈ ٤٫٩٨ غيغا)،
  وإذا Hugging Face مسكّر عندك بتقلك بوضوح واقترح تشغّل الـ VPN. بيوقف وبيكمّل، وبتتأكّد من الملف قبل ما تستعملو.
- أي نموذج بدك (المقترحة، رابط من Hugging Face، أو ملف ‎.gguf‎ عندك)، وكل نموذج إله «جرّبيه». CUDA تنزيل زيادة (≈ ٦٨٠ ميغا) بس إذا قلت إي.
- السجل (engine.log و mind.log و settings.log) بيكتب أنواع وأرقام وأوقات بس — أبداً شو كتبت ولا اسم أغنية ولا ملف.

جرّب بإيدك:
  ١. ثبّتها من Sahar-Setup-0.20.0.exe؛ دوّر على «سحر» بقائمة ابدأ؛ أعد تشغيل الجهاز وشوف إذا طلعت لحالها.
  ٢. افتح «إعداداتي» وغيّر حجمها؛ وبعدين شغّل المثبّت مرة تانية والنافذة مفتوحة (لازم تتسكّر هي وسحر وترجع سحر، وإعداداتك متل ما هي).
  ٣. شغّل أغنية؛ افلت ملف عليها؛ اربط Claude Code وخلّيه يسألك إذن.
  ٤. افتح «النماذج» وكبّس «نزّليه» (≈ ٥ غيغا)؛ وقّفه وكمّله؛ لما يخلص كبّس «جرّبيه» وصوّرلنا الأرقام.
  ٥. «دوّر على تحديث» من أيقونتها؛ وبالآخر أزلها من الإعدادات وجاوب «لا» (لما ترجع تثبّتها لازم ترجع متل ما كانت).

من 0.11.0 — قائمتها الجديدة وصندوق الحكي 💬
-------------------------------------------------
- القائمة الدائرية راحت. كبسة يمين عليها (أو Ctrl+Alt+S من أي مكان) بتفتح بطاقة هادية جنبها:
  فوق سطرها هي «شو بدك نعمل؟» وتحتو أهم شي هلق (المؤقت، الصلاة الجاية، القرآن، أو قديش باقي لترجع تحكي)،
  وتحتو صندوق حكي، وبلاطاتها التلاتة (نلعب؟ · بسكت شوي · بغفى شوي)، وأربع أدوات (مؤقت · ملاحظة · استماع · الحافظة).
  قمرها بيقعد على زاوية البطاقة يلي جنبها لما تكون مفتوحة.
- الكبستين عليها ما عادوا يفتحوا القائمة: صاروا نكشتين (نطّة وضحكة) متل ما طلبت.
- بالكيبورد: Tab والأسهم بيتنقّلوا، ١–٣ بيختاروا البلاطات، Enter بيفتح، Esc بيرجع وبعدين بيسكّر، والتركيز بيرجع للبرنامج يلي كنت فيه.
- صندوق الحكي (محلي، بلا ذكاء اصطناعي لسا) — جرّب تكتب:
  «مؤقت ٥» أو "timer 5" · «ملاحظة اشتري خبز» · «اسكتي» أو «اسكتي ساعة» · «نامي» · «نلعب» أو «نلعب الحقني / غمّضلي / الطابة / النجوم»
  · «ارقصي» · «نطّي» · «تمطّي» · «الصلاة» · «كيفك» — وأي شي تاني بتقلّك إنها لسا عم تتعلّم.
  الأرقام بأي شكل (٥ أو 5). بترد بسطرها فوق وبتنط. السجل بيكتب نوع الأمر بس (مثلاً chat: Timer)، أبداً مو يلي كتبتو.
- وجهها صار يتغيّر متل الرمشة: بتسكّر عيونها، بيتبدّل الوجه وهي مسكّرة، وبتفتح — ما عاد يبيّن وجهين فوق بعض.
  والنكشة صارت شغلة وحدة: نطّة مع وجه «^ ^» (بلا الوجه الزهري يلي كان يطلع قبل).
- لما تفتح القائمة أو تبلّش لعبة ما عاد ترسم بمكان غلط ولا للحظة (نافذتها بتنقل لنافذة احتياط جاهزة بخطوة وحدة).
- الإيقونات مرسومة بإيد (رجفة خفيفة)، والخط Rubik جوّا البرنامج.
- المايكروفون مأجّل لمرحلة الصوت، وزر «إعداداتي» مخفي لحد ما يجي برنامج الإعدادات (0.12).

جرّب بإيدك: كبسة يمين عليها؛ Ctrl+Alt+S من أي برنامج؛ اكتب «مؤقت ٥»؛ ادخل على «بسكت شوي» واختار «نص ساعة»؛
اكبس كبستين عليها وتأكد إنها ما فتحت القائمة؛ افتح القائمة وهي بزاوية الشاشة.
بدنا رأيك: ألوان رأس البطاقة لكل مزاج — شوف docs/design/menu/header-tints.png (الهادي متل ما اعتمدناه؛ الباقي اقتراح).

من 0.10.1 — صارت لطيفة مع شريط المهام 🧩
-------------------------------------------------
- قبل كانت سَحَر ترسم على نافذة شفافة قد الشاشة كلها، فالويندوز وبرامج شريط المهام (متل Now Bar) كانوا يحسبوها
  برنامج ملء شاشة: Now Bar كان يختفي، والإشعارات ممكن تسكت. هلق نافذتها قدّها هي وبتمشي معها،
  وبتكبر بس وقت يلزم (القائمة، الألعاب، العرض، الفراشة) — ودايماً أصغر من الشاشة ولو ببكسل.
- بتختفي بس إذا برنامج ملء الشاشة على نفس الشاشة يلي هي عليها. على الشاشات التانية بتضل، بس ساكتة (بلا تعليقات).
  إذا انتقلت لشاشة فيها ملء شاشة بتختفي، ولما يخلص بترجع. السجل بيكتب رقم الشاشة (مو اسم البرنامج).

جرّب بإيدك (ما منقدر نجربها عالسيرفر):
  ١. شغّل Now Bar مع سَحَر: اتركها ترتاح، افتح قائمتها، العب «الحقني» — حبة Now Bar لازم تضل ظاهرة.
  ٢. خلّي إشعار يطلع وهي عالشاشة (مثلاً مؤقّت من تطبيق الساعة) — لازم يبيّن.
  ٣. إذا عندك شاشتين: شغّل فيديو ملء شاشة عالشاشة التانية — لازم تضل ظاهرة؛ وعلى شاشتها — لازم تختفي.
  ٤. افتح قائمتها وهي بزاوية الشاشة، وخلّيها تحكي، والعب «الطابة» — ما لازم ينقص شي من رسمها.

من 0.10.0 — شكلها الجديد وروحها ✨
-------------------------------------------
- شكلها الأصلي كلو باقي، ومعو:
  🌟 النجوم يلي حواليها صار إلها حافة دافية، فبتبيّن حتى فوق الشبابيك البيضا.
  🌙 سما صغيرة جواتها بأسفلها: لون ليلي ناعم مع ست نجمات بيضا بتلمع ونقاط صغيرة. لونها بيتغيّر مع مزاجها.
  😊 وجه فرحان: عيون متل الهلال وضحكة كبيرة وخدود أحمر شوي، لما تنط أو تكبس عليها.
- روحها: كلها بتتحرك متل كائن حي وبالكاد بتصرف من الجهاز —
  بتطوف لفوق ولتحت، بتتنفّس، بتميل شوي، ورقتها بتتأخر عنها وبترجف بعد النطّة،
  ولما تكبس عليها بتنط نطّة صغيرة (بتنضغط، بتطلع، بتنزل وبترجّ)، وكل كم ثانية بتنط لحالها أو بتطّلع عالجنب.
  عيونها بتلحق الماوس إذا قريب (لـ 400 نقطة) وجسمها بيميل شوي لعندو. القمر بيلف حواليها كل 16 ثانية.
- إذا "تأثيرات الحركة" (Animation effects) طافية بالويندوز: بتوقف كل الحركة وبتضل هادية، والقمر بيرتاح جنبها.
- 🏃 الحقني صارت بتنمسك: بتتعب مع الوقت، بعد كل هربة بترتاح شوي، ونطّاتها بتقصر. عادة بتمسكها خلال 10–20 ثانية.
- لما تكون بعيد عن الجهاز (ما في ماوس ولا كيبورد 5 دقايق) ما بتعمل حركات لحالها، حتى لو في أغنية شغالة.
- السجل (engine.log) صار بيكتب: إطفاء الجهاز أو تسجيل الخروج، النوم والصحيان، إذا المرة الماضية سكّرت بلا خروج طبيعي،
  وليش اختفت أو رجعت فوق ملء الشاشة. و"life: waiting" ما عاد يتكرر كل شوي.
- الإعدادات ما بتنحفظ فوق ملف خربان: بيضل نسخة .bad والملف ما بينمسح.

شو جرّب: اكبس عليها؛ قرّب الماوس منها وبعّدو؛ العب «الحقني»؛ طفّي "تأثيرات الحركة" من إعدادات الويندوز
(إمكانية الوصول ← التأثيرات المرئية) وشوف كيف بتهدى؛ اتركها شوي وشوفها كيف بتنط لحالها.
بدنا رأيك بشغلتين: (١) علو النطّة — شوف صورة hop-strip.png (8 لحظات من نطّة وحدة)، و(٢) ألوان السما جواتها بكل مزاج —
شوف 06-moods-sheet.png. الهادي (Calm) متل ما اعتمدناه؛ الـ 15 التانيين اقتراح.

من 0.9.0 — الألعاب 🎮
-------------------------------
"العبي" بالقائمة صار فيها:
- 🏃 الحقني: 45 ثانية، بتهرب من الماوس، وكل ما تكبس عليها بتمسكها نقطة.
- 🙈 غمّضلي: بتتخبّى بطرف الشاشة وبيبيّن شي صغير منها، وبعد 20 ثانية بتلمعلك. 3 جولات، وبتقلك بكم ثانية لقيتها بالمعدل.
- ⚽ الطابة: امسك الطابة بالماوس واشلفها، بتنط بالشاشة، وسحورة بتجيبها وبترجّعلك ياها (5 مرات).
- ⭐ لقط النجوم: 40 ثانية، النجوم بتنزل وسحورة بتلحق الماوس تحت لتلقطهن.
- 🎲 حركة عشوائية (متل "العبي" القديمة، مع الحركات الجديدة).
وقت اللعبة الماوس للعبة بس: Esc أو كبسة يمين بتوقفها، وبالآخر بتقلك النتيجة.

من 0.8.0 — ردّات فعل وحركات حيّة
--------------------------------
- إذا سحبتها وهزّيتها يمين وشمال بسرعة:
  😵 بتدوخ (عيون دوّامات ونجوم حول راسها)، أو 🤢 إذا الهزّة قوية بتستفرغ بشكل كرتوني وبعدين بتستحي،
  أو 😠 بتعصّب (حمرا وبخار) وبتزعل 20 ثانية: بتبعد عن الماوس، وإذا كبست عليها بتقلك "هِم! 😤"،
  وتالت نكزة لطيفة بتصالحك 💜. إذا هزّيتها مرة تانية خلال 5 دقايق، غالباً بتعصّب.
- حركات حيّة بدل الطيران بس: بتمشي على التاسك بار وبتقعد ترتاح، بتتمطّى متل القطة، بتتثاوب،
  بتحك راسها، بتقعد جنب الشباك يلي فاتحه وبتتفرّج، بتنط على طول الشباك، بترمي قمرها وبتلقطه،
  وبتلحق فراشة صغيرة.
- لما تبلّش تكتب، أحياناً بتقعد جنب شباكك (مش فوقه) وبتعمل حالها عم تكتب معك، وبتوقف لما توقف.

شو جرّب: اسحبها وهزّها؛ هزّها مرة تانية بعد شوي؛ "فرجيني حركاتك" من أيقونتها لتشوف الحركات الجديدة (26–36).

من 0.7.0
--------
النسخة النضيفة
---------------
- أول ما تشغّلها بتمسح كل شي خلّفته النسخ القديمة (الإعدادات، الملاحظات، الحافظة، السجل) وبتبلّش من الصفر. مرة وحدة بس.
  بعد التشغيل احذف مجلدات النسخ القديمة يلي فكّيتها بإيدك.
- تعارف: بتسلّم عليك وبتسألك شو بدها تناديك، وإذا انت شب ولا بنت. كلامها معك بيصير حسب جوابك ("اكتب" / "اكتبي")،
  وبتقلك "صباح الخير" باسمك. اسمك ما بينكتب بالسجل.
- تذكير الصلاة رجع قبل 10 دقايق (بـ 0.6.0 كان يطلع قبل دقيقة إذا عندك إعدادات قديمة).
- ما عادت تختفي فوق المتصفح المكبّر (كانت تحسبه ملء شاشة إذا شريط المهام مخفي تلقائياً). بتختفي بس مع ملء الشاشة الحقيقي،
  والسجل بيكتب نوع الشباك يلي اختفت فوقه لنعرف السبب إذا صارت مرة تانية.

من 0.6.0
--------
- 🕌 أوقات الصلاة بالقائمة: أول مرة بتسألك عن مدينتك، وبعدين بتفرجيك الصلاة الجاية وقديش باقي، وأوقات اليوم الست.
  بتنحسب على جهازك بلا نت، على توقيت الجهاز. طريقة الحساب بتختارها من السطر "طريقة الحساب" (أم القرى افتراضياً،
  رابطة العالم الإسلامي، المصرية، كراتشي، أمريكا الشمالية). "المدينة: … — غيّر" لتغيّر المدينة.
  قبل كل صلاة بـ 10 دقايق بتذكّرك (وجّ التذكير، بتلفت انتباهك، وبتقول "بعد 10 دقايق العصر" مثلاً).
  وقت الأذان بتهدى 5 دقايق: لا تعليقات ولا حركات كبيرة. ما في صوت أذان بهالنسخة.
  اسم المدينة بيروح لـ Open-Meteo مرة وحدة لنعرف مكانها، وما بينكتب بالسجل.
- 🎧 الاستماع بالقائمة:
  🎵 موسيقى: ⏮️ السابق، ⏯️ تشغيل/إيقاف، ⏭️ التالي لأي برنامج عم يشغّل (سبوتيفاي، يوتيوب…)، وفقاعتها بتقول شو عم يشتغل.
  📖 قرآن: 114 سورة (آخر وحدة سمعتها أول شي) و6 قرّاء (العفاسي، عبد الباسط، الحصري، المنشاوي، المعيقلي، السديس).
  وقت تشغّل القرآن بتوقّف الموسيقى، وبتلبس السماعات وبتغمض عيونها وبتهدى: لا رقص ولا تعليقات. لتوقفه: 🎧 ← ⏹️ وقّف القرآن.
  التلاوات من islamic.network (alquran.cloud)، ومسموحة للاستماع الشخصي. إذا ما في نت بتقلك "ما قدرت شغّل التلاوة هلق".

من 0.5.0
--------
- 📋 الحافظة بالقائمة: آخر 20 شي نسخته (نص، رابط، صورة). كبسة على وحدة بترجّعها للحافظة، و"امسح الكل" بيمسح.
  ما بتحفظ شي من برامج كلمات السر يلي على الجهاز، ولا شي معلّم إنو خاص. وإذا نسخت شي بيشبه كلمة سر من المتصفح
  (متل إضافات كلمات السر)، بتبيّنه "🔒 ••••••" وما بتكتبه على الجهاز أبداً. كل شي بيضل على جهازك.
- بتعرف وقت يخلص تنزيل ملف، ووقت تاخد لقطة شاشة (Print Screen أو Win+Shift+S)، ووقت الجهاز يضل مشغول كتير دقيقتين.
- إذا الكاميرا أو المايك شغالين (مكالمة فيديو) بتهدى: ما بتعلّق وما بتعمل حركات كبيرة.
- بتعلّق بلطف أحياناً: إذا صار لك ساعة أو ساعتين على نفس البرنامج، أو صباح الخير أول النهار.
  مرة كل 45 دقيقة بالكتير، وإذا كبست عليها لتسكّر التعليق بتعلّق أقل. بتعرف اسم البرنامج بس، ما بتقرا شي من الشاشة.
- المطر (إذا بدك): كبسة يمين على أيقونتها ← "الطقس…" واكتب مدينتك. إذا في مطر جاي بالساعتين الجايين بتنبهك.
  اسم المدينة بيروح لـ Open-Meteo مرة وحدة، وبعدين بس الإحداثيات، مرة بالساعة.

من 0.4.0
--------
- القائمة الدائرية: كليك يمين أو كبستين عليها. فيها 6 أزرار:
  ⏱️ مؤقت (5 / 15 / 25 / 45 دقيقة أو وقت بتكتبه، مع حلقة وقت حواليها، ولما يخلص بتلفت انتباهك. كبسة عليها بتسكّت المؤقت).
  📝 ملاحظة سريعة (بتكتب وبتكبس Enter، وبتشوف آخر 3 ملاحظات).
  🌗 مستوى نشاطها. 🔕 لا تزعجني (نص ساعة، ساعة، ساعتين، أو لحد ما توقّفها). 😴 خبّيها ساعة. 🎲 العبي (حركة عشوائية).
  بتتسكّر بـ Esc أو بكبسة برّا. إذا كانت جنب حافة الشاشة بتصير نص دايرة.
- الحركات الـ25 كلها صارت موجودة. الجديدة: بتلحق الماوس، بتختبي ورا نافذة وبتطل، بتستحي إذا قرّبت الماوس كتير،
  بتدخل وبتسلّم أول ما تشغّل الجهاز، بتودّعك لما تسكّرها، بتنط على التاسك بار، بتلفت انتباهك بالأشياء المهمة،
  وبتغفى على أيقونة.
- "فرجيني حركاتك": كبسة يمين على أيقونتها ← "فرجيني حركاتك". بتعرض كل حركاتها ووجوهها ورا بعض، وتحتها اسم كل وحدة.
  كبسة عليها بتوقف العرض.

من 0.3.0 (لسا موجودين)
----------------------
- 10 طيرات مختلفة، وحركات: بتلعب مع قمرها، فضولية، بترقص مع الموسيقى، بتتنفّس، بتلف حوالين الماوس، ولحظات وجه صغيرة.
- أغنية من يوتيوب: سماعات. والمتصفح قدامك: ما بتطير فوق الفيديو.
- "افتح مجلد سَحَر" من قائمة أيقونتها: فيه ملف السجل engine.log لتبعتلي ياه.

من 0.2.0 (لسا موجودين)
----------------------
- بتعيش لحالها، وعيونها بتلحق الماوس.
- نشاطها: كبسة يمين على أيقونتها ← "نشاطها": هادية (كل 5–10 دقايق)، متوسطة (كل 1–3 دقايق)، نشيطة (كل نص دقيقة لدقيقة ونص).
- ما بتزعجك: وقت تكتب بتوقف وبتبعد عن مكان الكتابة. ووقت تحضر فيديو بتهدى.
- بتتعلّم ذوقك: إذا كبست عليها بعد حركة بتعملها أكتر، وإذا شلتها من نصها بتخففها.
- بتعرف روتينك، بتذكّرك بالاستراحة بعد ساعتين، وبعد نص الليل بتصير غامضة.
- إذا غبت 5 دقايق بتنام بالزاوية، ولما ترجع بتصحى.
- لترجّع تعلّمها من الأول: سكّرها وامسح الملف %AppData%\Sahar\life.json

كيف تثبّتها
-----------
1. نزّل Sahar-Setup-0.20.0.exe من صفحة النسخة («test-build») على GitHub وشغّلو.
2. الويندوز رح يقلك «Windows protected your PC» (هاد SmartScreen) لأن النسخة مش موقّعة لسا. طبيعي:
   كبّس على «More info» (معلومات إضافية) ← بيطلع زر «Run anyway» (تشغيل على أي حال) ← كبّس عليه.
   هالرسالة بتطلع أول مرة بس؛ التحديثات من جوّا سَحَر ما بتطلّعها.
3. اختار إذا بدك ياها تشتغل مع الويندوز ← «التالي» ← «إنهاء». سَحَر بتطلع تحت عاليمين، فوق التاسك بار.
   بدك النسخة المحمولة بلا تثبيت؟ فك الضغط عن Sahar-0.20.0-test-win-x64.zip بأي مجلد وشغّل Sahar.Engine.exe
   (نفس تحذير SmartScreen؛ خلّي كل الملفات والمجلدات يلي جنبها سوا). إذا كنت مشغّلها من الـ zip: المثبّت بيسكّرها لحالو؛ بعد التثبيت احذف المجلد القديم.
4. للإغلاق: كبسة يمين على أيقونتها جنب الساعة (يمكن تكون مخبّاية تحت السهم ^) ← "إغلاق / Quit".
   "إخفاء ساعة" بيخبّيها ساعة وبترجع لحالها.

شو تجرّب
---------
- كبسة عليها: بتنضغط وبتضحك.
- اسحبها بالماوس: بتتعلّق من ورقتها وبتتأرجح. إذا رميتها بسرعة بتطير وبتتدحرج وبتوقف جوّا الشاشة.
- خلّي الماوس فوقها شوي: بتميل لعندك.
- شغّل فيديو أو لعبة على كامل الشاشة: لازم تختفي، وترجع لما تطلع. نافذة مكبّرة عادية ما لازم تخبّيها.
- افصل النت ورجّعه، وافصل الشاحن ورجّعه (عاللابتوب): لازم يتغيّر وجّها.
- اتركها 5 دقايق بلا ماوس ولا كيبورد: بتنام، ولما ترجع بتصحى.
- قفل الجهاز (Win+L) وافتحه: نفس الشي.
- لقطة شاشة: سَحَر ما بتطلع بلقطات الشاشة، وهاد مقصود.

فحوصات يدوية مهمة (ما بتنجرّب على GitHub)
-----------------------------------------
- شاشتين بتكبير مختلف (مثلاً اللابتوب 150% والشاشة 100%): اسحبها من وحدة للتانية. لازم يضل حجمها نفسه، تكون واضحة مش مغبّشة، وما ترجف عالحدود.
- حطها عالشاشة الخارجية وافصلها (أو غيّر الدقة): لازم ترجع لحالها عالشاشة الباقية.
- التاسك بار عاليسار أو فوق، أو مخفي تلقائياً: "تقعد" و"تطل" لازم يستعملوا حافته الحقيقية.
- Win+Tab و Alt+Tab: ما لازم تختفي.
- لعبة أو فيديو بكامل الشاشة: بتختفي كلياً (ولا حتى نقطة)، وبترجع لمكانها لما تطلع.
- نيّم الجهاز وصحّيه، وحدّث تعريف كرت الشاشة وهي شغالة، وادخل بـ Remote Desktop واطلع: لازم تضل مرسومة.
- سكّر Explorer وافتحه (من مدير المهام): أيقونتها لازم ترجع جنب الساعة. كبسة عالأيقونة بترجّعها إذا كانت مخبّاية.
- لقطة شاشة عادية: ما لازم تطلع فيها.
- إشعارات ويندوز لازم تضل تطلع وسَحَر شغالة.
- اكتب بالمتصفح (مثلاً بحث بجوجل): لازم توقف حركتها وتبعد إذا كانت قريبة.
- شغّل أغنية بسبوتيفاي: لازم تلبس السماعات وترقص أحياناً.
- شغّل أغنية بيوتيوب والمتصفح قدامك: سماعات وبس، بلا طيران. روح لنافذة تانية: بترجع تتحرك وترقص. وقّف الأغنية: بتوقف رقص.
- خلّيها على "نشيطة" ربع ساعة: لازم تشوف حركات كتير مختلفة، مش بس طيران.
- كبستين على التاتش باد، وكليك يمين: لازم تفتح القائمة. جرّبها وهي بكل زاوية من الشاشة: كل الأزرار لازم تبيّن.
- حط مؤقت 5 دقايق ونيّم الجهاز 10 دقايق: لما يصحى لازم يخلص المؤقت فوراً.
- اكتب ملاحظة بالعربي (بلغة الكيبورد العربي): لازم تنحفظ وتبيّن صح.
- سكّرها من أيقونتها: لازم تودّعك وتتحوّل لنجوم.
- انسخ كلمة سر من برنامج كلمات السر (Bitwarden أو 1Password…) أو من إضافته بالمتصفح: ما لازم تطلع مكشوفة بالحافظة تبعها.
- نزّل ملف حقيقي من المتصفح، وخود لقطة بـ Win+Shift+S، وافتح مكالمة فيديو: لازم تتفاعل متل ما هو مكتوب فوق.
- شغّل الطقس بمدينتك.
- "لا تزعجني" تبع ويندوز (Focus Assist) ما إلو طريقة رسمية لنعرفه، فاستعمل "لا تزعجني" تبعها من قائمتها.
- بعد ساعتين شغل متواصل: لازم يطلع وجّ الاستراحة ☕.

- 🕌 قارن أوقات مدينتك مع جامعك، واستنى تذكير صلاة حقيقي (10 دقايق قبل).
- 🎵 شغّل أغنية بسبوتيفاي وجرّب ⏮️ ⏯️ ⏭️ من قائمتها، وشوف إذا الفقاعة بتقول اسم الأغنية.
- 📖 شغّل سورة والسماعات بأذنيك وأغنية شغالة: لازم توقف الأغنية وتبلش التلاوة، وسَحَر تهدى. وبآخر السورة بترجع عادي.

بهالنسخة لسا ما في: الأصوات. هي بالخطط الجاية.

إذا صار شي غلط
--------------
ابعتلي:
- شو عملت وشو صار (ولقطة شاشة أو فيديو قصير إذا قدرت).
- ملف السجل engine.log: كبسة يمين على أيقونتها ← "افتح مجلد سَحَر"، وابعتلي الملف.
  (أو الصق %LocalAppData%\Sahar بشريط العنوان بمستكشف الملفات.)


Sahar — test build 0.20.0 (Windows)
==================================

What's new in 0.20.0 — fixes from the first real test of tools 🔧
-------------------------------------------------
- Updating from inside Sahar now continues where it stopped when the internet weakens or drops, instead of starting from zero.
- Pictures and voice clips are now checked by themselves, quietly, when she starts and whenever the Groq key or the
  internet changes. No need to press «جرّب» any more. The check sends no description and draws no picture.
- If you ask for a picture or a voice clip while it is not ready, she tells you why, plainly (e.g. «الرسم مو جاهز هلق،
  النت مقطوع؟»), instead of pretending.
- The voice check now tells the truth: when Groq says no, you see why. If the voice model's terms need accepting, «الأدوات»
  says so («لازم تقبل شروط نموذج الصوت مرة وحدة بموقع Groq») with the link and a button that opens it.
- She understands «بدي ترسمي», «ترسميلي», «رسمة», «صورة» when you ask for one, and «قوليلي بصوتك»; plain talk about
  pictures stays plain talk.
- Asking for another picture before Pollinations' wait is over: she says «لحظة، عم حضّر الرسمة…», waits herself, then draws.
- «ارسميلي شكلك» now draws her real look: the small soft glowing creature with stars inside, the green sprout on her head
  and her little moon.
- After a picture or a voice clip she says what really happened: «رسمتلك ياها 🎨» or «عملتلك الملف الصوتي 🎙️».
- When a tool returns an error, she names the tool and points to the card above.
- Talking to her online after she drew or used a tool, she knows it happened (only what happened, never what was sent
  or returned).
- The ask card now reads «text: اهلين يا صديقي» in the right order, for Arabic and English values.
- The small Pollinations logo on pictures stays: the free, key-less service has no way to remove it, and Sahar does not
  crop the picture.

What's new in 0.19.0 — tools 🧰✨
-------------------------------------------------
- You can give her tools: a new page in her settings called «الأدوات».
- Add a «رابط» (an MCP server link) or a «برنامج» (an .exe on your PC). You see what each tool does, with its full
  description, before you turn it on; every tool starts off.
- When you ask her in the chat, she asks «بشغّل…؟» before using any tool. You can set «دايماً» (always) on «الأدوات»,
  except for tools that delete, send something in your name or touch money: those ask every time.
- What a tool returns shows in its own card in the chat, labelled with where it came from; then she tells you briefly
  what is in it.
- If a server changes a tool's description after you approved it, she stops it and asks you again. If the program file
  changes, it is paused until you approve it.
- Each program runs on its own: if it hangs or eats too much memory it is stopped, and it closes with her.
- «ارسميلي…»: she draws a picture (Pollinations, free, no key), saves it in Pictures\Sahar, with «افتح المجلد».
- «اعمليلي ملف صوتي…»: she makes a voice clip in a Saudi voice (Groq, the same key as «العقل أونلاين», up to 200
  characters) with a play button.
- Press «جرّب» once for pictures and for voice clips before they can be used.
- Not yet: video, Node and Python programs, servers that need a sign-in.
- The logs never hold what was sent to a tool, what it returned, or any file name.

What's new in 0.18.0 — the big brain 🧠🌙
-------------------------------------------------
- She can think with a much smarter local brain: Qwen 3.6 (35B), all on your PC, no internet.
- Just download its file in your browser (Qwen3.6-35B-A3B-Q4_K_M.gguf, about 20.5 GB) and leave it in Downloads. She finds it, checks it, switches to it and tells you.
- Made for a PC with 32 GB of RAM: part of it sits on the graphics card and part in RAM; she splits it herself.
- Its first start takes longer (up to a few minutes), and its replies are a little slower than the small brain's, but much smarter.
- If it does not run on your PC she goes back to the small brain by herself and tells you. You can switch between them in «النماذج».
- A cut or broken file is not used and not deleted; she asks you to download it again.

What's new in 0.17.2 — the online brain no longer says «no internet» too soon 🔌
-----------------------------------------------
- The first online request gets more time (connect 10 s, first byte 20 s; a VPN's cold start), and opening the chat
  window warms the connection with a request that spends no chat quota (Groq GET models, OpenRouter GET key).
- «ما في نت» only when no provider could be reached at all; a slow or unreachable provider alone waits a minute while the
  others are tried; the rest is one minute (was three) and online comes back by itself.
- OpenRouter's free default is now google/gemma-4-26b-a4b-it:free; a 429 on a free model takes its one retry on another
  free model (gemma-4-31b); Nemotron 3.5 Super VL and ERNIE 5.5 Flash are in the list (their Arabic is not verified).
- Quran: the player runs on its own thread, so starting a surah no longer freezes her for seconds.
- Other apps (File Explorer most) no longer lag because of her: the global window-show hook is gone (the copy dialog is
  found by a 2 s poll for a visible window, only with «النسخ» on), the 2 s media-session poll on her UI thread is gone
  (one media manager, events, 1 s debounce), and the fullscreen check runs on focus changes plus once a second.
- «خبّيني ساعة» rests her sensors and unloads her brain until she is back; each activity toggle stops its own sensor.
  llama-server: 4 CPU threads with every layer on the GPU, --poll 0, --prio -1; the GPUs are listed once per Mind run.
- «ابعت سجلّي» adds perf.txt (numbers only): UI-thread stalls (p95, max), each sensor's cost and rate, process threads.

What's new in 0.17.1 — the «العقل أونلاين» page, tidied 🧹
-----------------------------------------------
- The cards no longer touch: her status, «محلي فقط» and «قبل ما نبلّش» each sit apart, as on the other pages.
- Each provider is one tidy header: its number, name, key chip and small up/down arrows; today's requests under it.
- Model ids, URLs and keys read left-to-right, whole (no more clipped «joogle/…»).
- «مزوّد مخصّص (متقدّم)» is folded until you open it; «جرّب عقلي» shows only once a key is saved.
- The sidebar fits the window's own height, so there is one scrollbar.

What's new in 0.17.0 — an online brain for words 🌐
-----------------------------------------------
- In the chat window she can answer from an online model you pick (Groq or OpenRouter free models, or any
  OpenAI-compatible endpoint), long and quick; everything that does something stays with her local brain.
- New settings page «العقل أونلاين»: provider, model, key (sealed on this PC, never in settings or logs), key test, order,
  today's requests, «محلي فقط» (nothing leaves the PC), and a one-time note on what is sent.
- A tiny «أونلاين» / «محلي» badge on each answer and a chip in the chat to switch; she says once when today's online
  requests are used up and goes on locally; she remembers the last turns after a restart.

What's new in 0.14.0 — the installer, her settings, her activities and her brain 🌙
-----------------------------------------------
Everything since 0.11 in one build:
- Installer: Sahar-Setup-0.20.0.exe, per user, no admin, %LocalAppData%\Programs\Sahar, «سحر» in the Start menu, start with
  Windows (ticked). It installs the settings app and her brain (Sahar.Mind.exe and the pinned llama.cpp runtime, Vulkan
  and CPU) beside her; no model is bundled — she downloads one in the app when you say yes.
- Updates: she asks in her bubble (yes / later) and never updates without a yes; the setup is checked against a signed
  manifest. By hand: right-click her icon → «دوّر على تحديث». An update or a reinstall closes an open settings window
  (it saves first) and keeps your settings, notes and log. Uninstall (Settings → Apps) removes everything she installed
  and Sahar's Claude Code hooks (your other Claude settings stay); it asks before deleting her data (default: no).
- «إعداداتي»: her own settings window (WebView2), every change applied at once; pages for Sahar, Menu, Prayer, Listening,
  Activities, Brain, Models, About you, Today, General, Privacy and About.
- Activities: a small tag under her with one thing at a time (music, weather, Claude Code, the shelf, copies, volume,
  battery, camera/mic, while you were away, screen time); cards on click; only urgent things over a fullscreen app.
- Her brain: a local language model (llama.cpp b12207), downloaded only on your yes (Gemma 4 E4B ≈ 4.98 GB), resumable,
  hash-checked; any model you like; unloads after 5 minutes idle. Logs hold kinds, counts and times only.

From 0.11.0 — her new menu and a chat box 💬
-----------------------------------------------
- The radial ring is gone. A right-click on her (or Ctrl+Alt+S from anywhere) opens a quiet card beside her: her
  line «شو بدك نعمل؟», under it the one most urgent thing (a running timer, the next prayer, the Quran, or how long
  she stays quiet), a chat box, her three tiles (play · hush · nap) and four tools (timer · note · listen · clipboard).
  While it is open her moon rests on the card's corner next to her.
- A double-click no longer opens the menu: it is two pokes (a hop and a laugh), as asked.
- Keyboard: Tab and the arrows move, 1–3 pick the tiles, Enter opens, Esc goes back then closes; focus returns to
  the window you were in.
- The chat box (local, no AI yet) understands timers, notes, hush, sleep, games, her moves (dance, hop, stretch),
  prayer and greetings, in Arabic or English, with any digits. She answers in her line and hops. The log keeps the
  kind of command only (e.g. "chat: Timer"), never what you typed.
- Her face now changes like a blink: the eyes close, the face swaps while they are shut, the eyes open — never two
  faces at once. A poke is one thing: a hop with her «^ ^» face (no pink "poked" face first).
- Opening the menu or starting a game no longer draws her in the wrong place for a moment (her drawing moves to a
  ready spare window in one step).
- Hand-drawn icons (a slight wobble) and the Rubik font inside the app.
- The mic waits for the voice phase; the «إعداداتي» button stays hidden until the settings app arrives (0.12).

Please check by hand: right-click her; press Ctrl+Alt+S in another app; type «مؤقت ٥»; open «بسكت شوي» and pick
«نص ساعة»; double-click her and see that the menu stays closed; open the menu with her in a screen corner.
We'd like your view on the card's header colour per mood: docs/design/menu/header-tints.png (Calm as approved;
the others are a proposal).

From 0.10.1 — friendly to the taskbar 🧩
-----------------------------------------------
- Sahar used to draw on a transparent window as big as the whole screen, so Windows and taskbar tools (such as
  Now Bar) took her for a fullscreen app: Now Bar hid, and notifications could go quiet. Now her window is her size
  and moves with her; it grows only while something needs it (her menu, a game, her showcase, the butterfly) and is
  always at least a pixel short of a whole screen.
- She hides only when the fullscreen app is on the screen she is on. On other screens she stays, quietly (no
  comments). Moved onto a screen with a fullscreen app she hides, and comes back when it ends. The log names the
  screen by number (never the app's title).

Please check by hand (CI cannot):
  1. Run Now Bar with Sahar: leave her resting, open her menu, play the chase — Now Bar's pill must stay.
  2. Let a notification appear while she is on screen (e.g. a timer in the Clock app) — it must show.
  3. With two screens: a fullscreen video on the other screen — she stays; on her screen — she hides.
  4. Open her menu with her in a corner, let her talk, play the ball game — nothing of her drawing is cut off.

From 0.10.0 — her new look and her soul ✨
-------------------------------------------------
- All of her original look stays, plus: a warm edge on her stars (they read on white windows), a little night sky
  inside her lower body with six twinkling white stars and dots (it takes her mood's colour), and a happy face
  (crescent eyes, a big smile, warmer cheeks) when she hops or you tap her.
- Her soul: she floats, breathes, sways a little, her leaf lags behind and wobbles after a hop; a tap makes her hop
  (squash, rise, land with a jiggle); every few seconds she hops or glances aside by herself; her eyes follow the
  mouse within 400 px and she leans toward it. The moon laps her every 16 s. All of it runs on the compositor.
- With Windows "Animation effects" off she rests completely; the moon rests beside her.
- 🏃 The chase is catchable: she tires, rests after each dart, and her darts get shorter — usually caught in 10–20 s.
- Away (no mouse or keyboard for 5 minutes) she does nothing by herself, even with a song playing.
- engine.log now records shutdown/sign-out, sleep/resume, a previous run that ended without exit, and why she hid
  or came back over a fullscreen app; "life: waiting" no longer repeats.
- Settings are never saved over an unreadable file (a .bad copy is kept).

Try: tap her; bring the mouse near and away; play the chase; turn off Windows "Animation effects"
(Accessibility → Visual effects) and watch her rest; leave her alone a while and see her hop by herself.
Two things we need your word on: (1) the hop height — see hop-strip.png (eight moments of one hop), and
(2) the night colours per mood — see 06-moods-sheet.png. Calm is the approved one; the other 15 are a proposal.

From 0.9.0 — games 🎮
-----------------------------
"العبي" in her menu now offers: 🏃 chase (45 s, she runs from the pointer, a click catches her), 🙈 hide and seek
(she hides at an edge with a bit showing, a hint after 20 s, 3 rounds, your average time), ⚽ ball (grab and flick it,
it bounces, she fetches it back, 5 times), ⭐ star catch (40 s, she follows the pointer along the bottom), and 🎲 a
random move. During a game the mouse is the game's: Esc or a right-click stops it; she tells you the score.

From 0.8.0 — reactions and living moves
---------------------------------------
- Drag her and shake her left and right quickly: 😵 she gets dizzy (spiral eyes, stars), 🤢 after a hard shake she is
  sick in a cartoon way and then a little embarrassed, or 😠 she gets angry (red, steam) and sulks for 20 s: she keeps
  away from the pointer, a click gets "هِم! 😤", and the third gentle poke makes up 💜. Shake her again within 5 minutes
  and she is likely to get angry.
- Living moves instead of mostly flying: she walks on the taskbar and sits, stretches like a cat, yawns, scratches her
  head, sits beside your window and watches, hops along a window, tosses her moon and catches it, chases a butterfly.
- When you start typing she sometimes sits beside your window (never over it) and pretends to type along.

Try: drag and shake her; shake her again a bit later; "Show me your moves" from her tray icon for the new moves (26–36).

From 0.7.0 — the clean version
------------------------------
- Its first start removes everything older test builds left (settings, notes, clipboard, log) and starts fresh, once.
  Delete the folders of old builds you unzipped yourself.
- Hello: she greets you and asks what to call you and whether you are a man or a woman; her Arabic then addresses you
  the right way ("اكتب" / "اكتبي") and her good morning uses your name. Your name never reaches the log.
- The prayer reminder is 10 minutes before again (0.6.0 gave it 1 minute before with an older settings file).
- She no longer vanishes over a maximized browser (it counted as fullscreen with an auto-hidden taskbar); she hides only
  for real fullscreen, and the log names the window class she hid over.

From 0.6.0
----------
- 🕌 Prayer times in her menu: the first time she asks your city, then shows the next prayer, the time left, and today's six times.
  Computed on your PC, offline, in your PC's time zone. Pick the method from the "طريقة الحساب" line (Umm al-Qura by default,
  Muslim World League, Egyptian, Karachi, North America); "المدينة: … — غيّر" changes the city.
  10 minutes before each prayer she reminds you (the reminder face, she draws your eye, and says e.g. "بعد 10 دقايق العصر").
  At the adhan she stays quiet for 5 minutes: no comments, no big moves. No adhan sound in this build.
  Your city goes to Open-Meteo once to find where it is, and never reaches the log.
- 🎧 Listening in her menu:
  🎵 Music: ⏮️ previous, ⏯️ play/pause, ⏭️ next for whatever app plays (Spotify, YouTube…); her bubble says what is playing.
  📖 Quran: 114 surahs (the last one you heard first) and 6 reciters (Alafasy, Abdul Basit, Al-Husary, Al-Minshawi, Maher
  Al-Muaiqly, As-Sudais). Starting it pauses your music; she wears headphones, closes her eyes and goes quiet: no dance, no
  comments. To stop: 🎧 → ⏹️ وقّف القرآن. Recitations stream from islamic.network (alquran.cloud), free for personal listening.
  With no internet she says "ما قدرت شغّل التلاوة هلق".

From 0.5.0
----------
- 📋 Clipboard in her menu: the last 20 things you copied (text, links, images). Click one to copy it again; "Clear all".
  Nothing from password-manager apps or content marked private is kept. A password-looking copy from a browser (password
  extensions) shows as "🔒 ••••••" and is never written to disk. Everything stays on your PC.
- She notices a finished download, a screenshot (Print Screen or Win+Shift+S) and a CPU busy for two minutes.
- Camera or microphone on (a video call): she goes quiet — no comments, no big moves.
- Gentle comments now and then: an hour or two on the same app, or good morning. At most every 45 minutes, and less
  if you click them away. She only knows the app's name; she reads nothing on your screen.
- Rain (if you want it): right-click her icon → "Weather…" and type your city. Rain within two hours: she tells you.
  Your city goes to Open-Meteo once, then only its coordinates, once an hour.

From 0.4.0
----------
- The radial menu: right-click or double-click her. Six buttons:
  ⏱️ Timer (5 / 15 / 25 / 45 min or a time you type; a ring of time around her; when it ends she draws your eye, a click on her dismisses it).
  📝 Quick note (type, press Enter; the last 3 notes show under it).
  🌗 Activity. 🔕 Do not disturb (30 min, 1 h, 2 h, or until you turn it off). 😴 Hide 1 h. 🎲 Play (a random move).
  Esc or a click outside closes it; near a screen edge it becomes a half circle.
- All 25 moves now. New: she follows the pointer, hides behind a window and peeks, gets shy if the pointer keeps coming close,
  flies in and says hello when the PC starts, waves goodbye when you quit her, hops along the taskbar, draws your eye for
  important things, and naps on an icon.
- "Show me your moves": right-click her icon → "Show me your moves". She plays every move and face, with its name under her.
  A click on her stops the show.

Still here from 0.3.0
---------------------
- 10 different flights; plays with her moon, gets curious, dances to music, breathes, circles the pointer, small face moments.
- A song on YouTube: headphones; with the browser in front she does not fly over the video.
- "Open Sahar folder" in her icon's menu: engine.log is there to send.

Still here from 0.2.0
---------------------
- She lives on her own, and her eyes follow the mouse.
- Activity: right-click her icon → "نشاطها / Activity": Calm (every 5–10 min), Medium (1–3 min), Lively (30–90 s).
- She stays out of your way while you type, and calms down while you watch a video.
- She learns what you like (poke = more, grab mid-move = less) and your routine; break reminder after two hours; mystic after midnight.
- Away for 5 minutes: she naps in the corner and wakes when you are back.
- To reset what she learned: quit her and delete %AppData%\Sahar\life.json

Install it
----------
1. Download Sahar-Setup-0.20.0.exe from the release page ("test-build") on GitHub and run it.
2. Windows SmartScreen says "Windows protected your PC" because the build is not signed yet. That is expected:
   click "More info", then "Run anyway". Only the first time; Sahar's own updates do not show it.
3. Choose whether she starts with Windows → Next → Finish. Sahar appears bottom-right, above the taskbar.
   Portable instead: unzip Sahar-0.20.0-test-win-x64.zip anywhere and run Sahar.Engine.exe (same SmartScreen warning;
   keep the files and folders beside it together). Running her from the zip: the installer closes her for you;
   delete the old folder afterwards.
4. To quit: right-click her icon next to the clock (it may be under the ^ arrow) → "إغلاق / Quit".
   "Hide 1 h" hides her for an hour.

What to try
-----------
- Click her: she squishes and giggles.
- Drag her: she hangs from her leaf and swings. Throw her fast: she flies, spins and stops inside the screen.
- Rest the cursor on her: she leans toward it.
- Play a fullscreen video or game: she should hide, and come back after. A normal maximized window must not hide her.
- Turn the network off and on, unplug and replug the charger (laptop): her face should change.
- Leave the computer alone for 5 minutes: she falls asleep and wakes when you return. Same with Win+L and unlock.
- Screenshots: she does not appear in them, on purpose.

Manual checks (GitHub cannot test these)
-----------------------------------------
- Two monitors with different scaling (e.g. laptop 150 %, monitor 100 %): drag her across. Same size, crisp, no flicker at the border.
- Put her on the external monitor, then unplug it (or change resolution): she must come back onto the remaining screen.
- Taskbar on the left or top, or auto-hidden: sitting and peeking use its real edge.
- Win+Tab and Alt+Tab must not hide her.
- Fullscreen game or video: she disappears completely (not even a dot) and returns to the same spot after.
- Sleep/resume, a graphics-driver update while she runs, Remote Desktop in and out: she stays drawn.
- Restart Explorer (Task Manager): her tray icon comes back. Clicking the icon brings her back if hidden.
- Ordinary screenshots must not show her.
- Windows notifications must still appear while she runs.
- Type in a browser (e.g. a Google search): she stops moving and steps away if she is close.
- Play a song in Spotify: headphones on, and she dances now and then.
- Play a song on YouTube with the browser in front: headphones only, no flights. Switch to another window: she moves and dances again. Stop the song: the dance stops.
- Leave her on Lively for 15 minutes: you should see many different moves, not just flights.
- Double-click on a touchpad, and right-click: the menu opens. Try it with her in every corner: every button shows.
- Start a 5-minute timer and sleep the PC for 10 minutes: when it wakes, the timer ends right away.
- Write a note in Arabic (Arabic keyboard layout): it is saved and shows correctly.
- Quit her from her icon: she waves goodbye and turns into stars.
- Copy a password from a password manager app or its browser extension: it must never appear in clear in her list.
- Download a real file in a browser, take a Win+Shift+S snip, start a video call: she reacts as described above.
- Turn on the weather for your city.
- Windows' own "Do not disturb" (Focus Assist) has no official way to be read; use her own "Do not disturb" in her menu.
- After two hours of non-stop work: the break face ☕.

- 🕌 Compare your city's times with your mosque, and wait for a real prayer reminder (10 minutes before).
- 🎵 Play a song in Spotify and try ⏮️ ⏯️ ⏭️ from her menu; the bubble should name the song.
- 📖 Play a surah with headphones on while a song plays: the song pauses, the recitation starts, Sahar goes quiet,
  and at the end of the surah she is back to normal.

Not in this build yet: sounds (a later plan).

If something goes wrong
-----------------------
Send me what you did and what happened (a screenshot or short video helps), and the log file engine.log:
right-click her icon → "Open Sahar folder" (or paste %LocalAppData%\Sahar into Explorer's address bar).
