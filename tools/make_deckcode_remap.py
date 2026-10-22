# Builds deckcode-remap.json: modern dbfIds -> the 2017 card they are a copy of, and hero skins -> class.
import json, sys, xml.etree.ElementTree as ET
carddefs, old_json, out = sys.argv[1], sys.argv[2], sys.argv[3]
old = {c['dbfId']: c for c in json.load(open(old_json)) if 'dbfId' in c}
CLASSES = {2:'druid',3:'hunter',4:'mage',5:'paladin',6:'priest',7:'rogue',8:'shaman',9:'warlock',10:'warrior'}
cards, heroes = {}, {}
for e in ET.parse(carddefs).getroot():
    dbf = int(e.get('ID'))
    tags = {t.get('enumID'): t.get('value') for t in e.findall('Tag')}
    ctype = tags.get('202')
    if ctype == '3':  # hero
        cls = CLASSES.get(int(tags.get('199') or 0))
        has_cost = int(tags.get('48') or 0) > 0
        if cls and not has_cost and dbf not in old and (tags.get('321') == '1' or e.get('CardID','').startswith('HERO_')):
            heroes[str(dbf)] = cls
        continue
    copy_of = tags.get('858')
    if copy_of and int(copy_of) in old and old[int(copy_of)].get('collectible') and old[int(copy_of)].get('type') in ('MINION','SPELL','WEAPON','HERO') and dbf not in old:
        cards[str(dbf)] = int(copy_of)
json.dump({"comment": "Deck codes from today's Hearthstone use new ids for reprinted cards (Core, Classic) and new hero skins. "
           "This maps them to the December 2017 cards. Generated from HearthstoneJSON CardDefs.xml (tag 858 = copy of card).",
           "cards": dict(sorted(cards.items(), key=lambda kv: int(kv[0]))),
           "heroes": dict(sorted(heroes.items(), key=lambda kv: int(kv[0])))}, open(out, 'w'), indent=0)
print(len(cards), 'cards', len(heroes), 'heroes')
