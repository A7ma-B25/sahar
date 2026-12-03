import json, math, subprocess, sys, time, urllib.request
sys.stdout.reconfigure(encoding='utf-8')
exe, model = sys.argv[1:3]
p = subprocess.Popen([exe, '-m', model, '--host', '127.0.0.1', '--port', '8099', '--api-key', 'k', '--embedding', '--pooling', 'last',
                      '-ngl', '0', '-c', '4096', '-b', '4096', '-ub', '4096', '--parallel', '1', '--poll', '0', '--no-webui'],
                     stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
t0 = time.time()
while True:
    try:
        urllib.request.urlopen('http://127.0.0.1:8099/health', timeout=2); break
    except Exception:
        if p.poll() is not None or time.time() - t0 > 120: sys.exit(f'server did not start (exit {p.poll()})')
        time.sleep(.3)
print('ready', round(time.time() - t0, 1), 's')
def emb(texts):
    r = urllib.request.Request('http://127.0.0.1:8099/v1/embeddings', json.dumps({'input': texts}).encode(), {'Content-Type': 'application/json', 'Authorization': 'Bearer k'})
    d = sorted(json.load(urllib.request.urlopen(r, timeout=300))['data'], key=lambda x: x['index'])
    out = []
    for x in d:
        v = x['embedding']; n = math.sqrt(sum(a * a for a in v)); out.append([a / n for a in v])
    return out
docs = ['القهوة العربية بتنعمل من بن محمّص تحميص خفيف مع هيل، وبتنغلى ثلاث مرات على نار هادية.',
 'نبتة الصبّار بدها شمس كتير ومي قليل، مرة كل أسبوعين بالصيف ومرة بالشهر بالشتا.',
 'لغة بايثون بتستخدم المسافات لتحديد بلوكات الكود، وما فيها أقواس معقوفة.',
 'الجدار الناري بالويندوز بيمنع الاتصالات الداخلة إلا إذا في قاعدة بتسمحلها.',
 'القمر بيدور حول الأرض بحوالي 27 يوم وثلث، ونفس الوجه دايماً باتجاهنا.',
 'لتغيير دولاب السيارة: ارخي البراغي، ارفع السيارة بالكريك، شيل الدولاب، حط الاحتياط وشد البراغي.',
 'الميزانية الشهرية: نص الدخل للضروريات، 30 بالمية للرغبات، و20 بالمية للتوفير.',
 'A transformer model weighs every token against every other token using attention.',
 'مرض السكري من النوع التاني بيصير لما الجسم ما يستجيب منيح للأنسولين.',
 'قلعة حلب من أقدم القلاع بالعالم، وفيها آثار من آلاف السنين.',
 'لضغط الفيديو بدون ما تخسر جودة كتير استخدم ترميز H.265 ونسبة CRF حوالي 23.',
 'حقوق النشر بتحمي العمل من لحظة ما ينكتب، وما بدها تسجيل بأغلب الدول.']
qs = [('كيف بعمل قهوة عربية؟', 0), ('قديش لازم إسقي الصبار بالصيف؟', 1), ('ليش بايثون بتهتم بالمسافات؟', 2), ('شو بيعمل الجدار الناري؟', 3),
 ('قديش بياخد القمر ليدور حول الأرض؟', 4), ('بنشر الدولاب شو ساوي؟', 5), ('كيف قسّم راتبي؟', 6), ('شو هو الانتباه بنماذج المحوّلات؟', 7),
 ('شو سبب السكري النوع التاني؟', 8), ('احكيلي عن قلعة حلب', 9), ('كيف صغّر حجم الفيديو؟', 10), ('هل لازم سجّل كتابي لتحميه حقوق النشر؟', 11)]
off = ['شو رأيك نطلع مشوار بكرا؟', 'أنا زعلان اليوم', 'مين ربح كأس العالم 2018؟', 'شغّليلي أغنية', 'كيفك؟', 'وصفة تبولة', 'شو الفرق بين جافا وسي شارب؟', 'قديش عمر الشمس؟']
t = time.time(); dv = emb(docs); print('dims', len(dv[0]), 'docs', round(time.time() - t, 2), 's')
INS = 'Instruct: ابحثي عن المقاطع يلي بتجاوب على السؤال\nQuery: '
for name, pre in (('arabic-instruct', INS), ('english-instruct', 'Instruct: Given a question, retrieve passages that answer it\nQuery:'), ('none', '')):
    ok, hit, miss = 0, [], []
    for (q, want), v in zip(qs, emb([pre + q for q, _ in qs])):
        s = [sum(a * b for a, b in zip(v, d)) for d in dv]
        best = max(range(len(s)), key=s.__getitem__); ok += best == want; hit.append(round(s[want], 2))
    for q, v in zip(off, emb([pre + q for q in off])): miss.append(round(max(sum(a * b for a, b in zip(v, d)) for d in dv), 2))
    print(name, 'top1', ok, '/', len(qs), 'hits', sorted(hit), 'unrelated-max', sorted(miss))
import re
STOP = set('شو كيف قديش هل ليش لازم بدي مين وين هو هي على من في عن شي هاد هي اذا'.split())
def words(t):
    t = t.lower().translate(str.maketrans('أإآةى', 'اااهي'))
    out = set()
    for w in re.findall(r'[\w]+', t):
        w = re.sub(r'^[وفبلك]?ال', '', w) if len(w) > 4 else w
        if len(w) >= 3 and w not in STOP: out.add(w)
    return out
def shared(q, d):
    return sum(1 for a in words(q) if any(a == b or (len(a) >= 4 and len(b) >= 4 and a[:4] == b[:4]) for b in words(d)))
for name, pre in (('arabic-instruct', INS), ('none', '')):
    for by in (0.08, 0.12):
        ok, hit, miss = 0, [], []
        sc = lambda q, v: [sum(a * b for a, b in zip(v, d)) + by * min(2, shared(q, t)) for d, t in zip(dv, docs)]
        for (q, want), v in zip(qs, emb([pre + q for q, _ in qs])):
            s = sc(q, v); ok += max(range(len(s)), key=s.__getitem__) == want; hit.append(round(s[want], 2))
        for q, v in zip(off, emb([pre + q for q in off])): miss.append(round(max(sc(q, v)), 2))
        print('words', by, name, 'top1', ok, 'hits', sorted(hit), 'unrelated-max', sorted(miss))
long = ' '.join(docs)[:1800]
t = time.time(); emb([long]); print('1800 chars', round(time.time() - t, 2), 's')
p.kill()
