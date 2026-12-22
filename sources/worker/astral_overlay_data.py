"""Small account-scoped presentation snapshot for the FairyGUI in-game window."""
import datetime,hashlib,json,pathlib,sqlite3,time
from functools import lru_cache
import astral_personal_data as personal
import astral_card_names as card_names
import astral_game_catalog as game_catalog
ROOT=pathlib.Path(__file__).resolve().parent

def references(db=None):
 return game_catalog.hero_names(db),game_catalog.names('maps',db),game_catalog.names('modes',db)

def number(v):return '-' if v is None else f'{v:.2f}'.rstrip('0').rstrip('.')
def duration(v):return f'{int(v or 0)//60}분 {int(v or 0)%60}초'

def move_dice_text(detail):
 values=detail.get('dice_values');point=detail.get('move_point',0)
 if not values:return '이동 주사위 '+str(point)
 text='주사위 '+ ' + '.join(str(v) for v in values)
 adjustment=detail.get('adjustment')
 if adjustment:text+=(' + 보정 '+str(adjustment)) if adjustment>0 else ' − 보정 '+str(abs(adjustment))
 text+=' → 이동값 '+str(point)
 if detail.get('controlled'):text+=' · 지정'
 return text
def hp_change_text(before,after,detail):
 before=max(0,before);after=max(0,after);delta=after-before
 def maximum(key):
  value=detail.get(key)
  return str(value) if type(value) is int and value>=0 else '?'
 return 'HP '+str(before)+'/'+maximum('hp_max_before')+' → '+str(after)+'/'+maximum('hp_max_after')+' ('+('+' if delta>0 else '')+str(delta)+')'

def metric_rows(totals):
 turns=totals.get('turns',0);lines=[]
 for key,label in [('turns','플레이어 턴'),('deaths','기절'),('npc_last_hits','처치'),('effect_cards','효과 카드 사용'),('battle_cards','전투 기록'),('skills','스킬 사용'),('chip_selection_events','칩 선택 횟수'),('dice_events','이동 주사위 굴림 횟수'),('movement_distance','총 이동 거리 (칸)'),('damage_dealt','총 피해량 (가한 피해)'),('damage_taken','총 받은 피해량'),('max_battle_damage','최대 전투 피해'),('transferred_gold','코인 송금'),('received_gold','지원받은 코인'),('gold_increase','코인 획득'),('gold_decrease','코인 소모'),('gold_changes','코인 변동'),('hp_increase','HP 회복량'),('hp_decrease','HP 감소량'),('ally_support','아군 지원')]:
  if key=='gold_changes':lines.append([label,'','']);continue
  value=totals.get('battle_encounters' if key=='battle_cards' else key);
  if value is None:lines.append([label,'-','-']);continue
  lines.append([label,str(value),'-' if key in ('turns','max_battle_damage') or not turns else number(value/turns)])
 lines.append(['상점 방문',number(totals.get('shop_visits')),'-'])
 return lines


METRIC_KEYS=('turns','deaths','npc_last_hits','effect_cards','battle_cards','skills','chip_selection_events','dice_events','movement_distance','damage_dealt','damage_taken','max_battle_damage','transferred_gold','received_gold','gold_increase','gold_decrease','gold_changes','hp_increase','hp_decrease','ally_support','shop_visits')

def best_metrics(totals,others,own):
 result=[]
 for key in METRIC_KEYS:
  if key=='battle_cards':key='battle_encounters'
  value=totals.get(key)
  values=[v.get(key) for v in others]
  result.append(bool(key not in ('turns','gold_changes','shop_visits') and type(value) in (int,float) and value>0 and values and all(type(v) in (int,float) for v in values) and value==max(values)))
 return result

# Older summaries lack per-use attack changes. Read only affected matches
# and cache the small list of confirmed effects, never the replay itself.
from functools import lru_cache
import struct
@lru_cache(maxsize=8)
def _attack_effects(path,mtime,size):
 result={}
 for encounter in personal.battle_encounters(path.read_bytes()):
  for phase in encounter['phases']:
   side=phase['attacker'];items=side['cards']
   if any('attack_effect' in item for item in items):
    result[phase['battle_id'],side['player_id'],tuple(c['definition_id'] for c in items)]=[c.get('attack_effect') for c in items]
 return result

def _battle_cards_for_display(db,rid,bid,side,attacking,card_name):
 items=[{**c,'name':card_name(c['definition_id']) if c.get('definition_id') else '카드명 연결 미확인'} for c in side['cards']]
 if not attacking:return items
 if any(c['name']=='깨물기' and c.get('bonus') is None and 'attack_effect' not in c for c in items) and personal.replay.valid_id(rid):
  path=game_catalog.data_root(db)/'replays'/rid
  try:
   stat=path.stat()
   values=_attack_effects(path,stat.st_mtime_ns,stat.st_size).get((bid,side['player_id'],tuple(c['definition_id'] for c in items)),[])
   for item,value in zip(items,values):
    if value is not None:item['attack_effect']=value
  except (OSError,ValueError,KeyError,IndexError,TypeError,struct.error):pass
 for c in items:
  if c.get('bonus') is not None:continue
  if c['name']=='독니':
   c['effect_label']='반격 불가';c['effect_hint']='금린 2중첩 제거 · 반격 불가'
  elif c['name']=='깨물기':
   delta=c.get('attack_effect')
   c['effect_label']='각성 효과'
   if type(delta) is int and 0<=delta<=4:c['effect_label']='효과 +'+str(delta);c['applied_attack']=delta
   c['effect_hint']='각성 1중첩 획득 · 반격 불가'
 return items

def battle_result_label(phases):
 labels=[]
 if any(p.get('defeated') and p.get('own_attacker') is True for p in phases):labels.append('처치')
 if any(p.get('defeated') and p.get('own_attacker') is False for p in phases):labels.append('처치당함')
 return ' · '.join(labels)


def dodge_comparison(attack_face,dodge_face):
 if type(attack_face) is not int or type(dodge_face) is not int or not 0<=attack_face<=6 or not 1<=dodge_face<=6:return None
 return dodge_face>attack_face or attack_face==dodge_face==6

def metric_detail(db,owner,rid,pid,index,page=0,insight=None,records_cache=None):
 if type(page) is not int:return None
 if type(index) is not int or not 0<=index<len(METRIC_KEYS) or type(pid) is not int or not isinstance(rid,str):return None
 cache_key=(owner,rid,pid,index)
 value=records_cache.get(cache_key) if records_cache is not None else None
 if value is None:
  value=_metric_records(db,owner,rid,pid,index,insight=insight,action_cache=records_cache)
  if value is None:return None
  if records_cache is not None:records_cache[cache_key]=value
 page=max(0,min(page,value['pages']-1))
 result={**value,'page':page}
 for field in ('rows','damage_rows','card_uses','skill_uses','shop_details','row_chip_selections','row_chips','battle_details','shop_visuals'):
  if field in value:result[field]=value[field][page*8:page*8+8]
 return result

def metric_records_cache(store,owner,rid,pid):
 if not rid:return {}
 stamps=[]
 for name in ('plugin-game-catalog.json','plugin-card-names.json'):
  path=store.root/name
  try:
   stat=path.stat();stamps.append((stat.st_mtime_ns,stat.st_size))
  except OSError:stamps.append(None)
 # One match per worker. Metric and action keys already include player ID.
 signature=(owner,rid,store.db.total_changes,store.db.execute('PRAGMA data_version').fetchone()[0],tuple(stamps))
 cached=getattr(store,'_metric_records_cache',None)
 if cached is None or cached[0]!=signature:
  cached=(signature,{})
  store._metric_records_cache=cached
 return cached[1]

def shop_transfer_balances(insight):
 # Pair explicit shop transfer records with both participants' gold snapshots.
 # Equal repeated transfers are linked by occurrence order only when counts agree.
 groups={};sent={};received={}
 for person in (insight or {}).get('participants',[]):
  pid=person['player_id']
  for vi,visit in enumerate(person.get('shops') or []):
   for ti,t in enumerate(visit['transfers']):
    key=(visit.get('round') or None,pid,t['recipient'],t['amount'],t['received'])
    groups.setdefault(key,[]).append((pid,vi,ti))
  for event in person.get('timeline',[]):
   if event.get('kind')!='골드 변화':continue
   d=event.get('detail',{});t=d.get('transfer') or {}
   if t.get('source')!='shop':continue
   before,after=d.get('before'),d.get('after')
   if type(before) is not int or type(after) is not int:continue
   amount=t.get('amount');credit=t.get('received',amount);other=t.get('counterpart')
   if type(amount) is not int or type(credit) is not int:continue
   if t.get('direction')=='sent' and after-before==-amount:
    sent.setdefault((event.get('round') or None,pid,other,amount,credit),[]).append((before,after))
   elif t.get('direction')=='received' and after-before==credit:
    received.setdefault((event.get('round') or None,other,pid,amount,credit),[]).append((before,after))
 result={}
 for key,visits in groups.items():
  for field,values in (('sender',sent.get(key,[])),('recipient',received.get(key,[]))):
   if len(values)!=len(visits):continue
   for identity,(before,after) in zip(visits,values):result.setdefault(identity,{}).update({field+'_before':before,field+'_after':after})
 return result


def card_use_results(db,owner,rid,pid,participant):
 return action_results(db,owner,rid,pid,participant,False)

def _action_projection(db,owner,rid,pid,cache,insight):
 import astral_replay_view as replay_view
 key=(owner,rid,pid,'actions')
 if key not in cache:
  cache[key]=replay_view.view(db,owner,rid,action_player=pid,action_insight=insight) if db.execute("SELECT 1 FROM sqlite_master WHERE name='personal_replay_views'").fetchone() else {}
 return cache[key]

def action_results(db,owner,rid,pid,participant,skill,cache=None,insight=None):
 from collections import defaultdict
 kind,field=('스킬','skill_id') if skill else ('효과 카드','definition_id')
 uses=[e for e in participant['timeline'] if e['kind']==kind]
 if not uses:return []
 groups=defaultdict(list);expected=defaultdict(list)
 for e in uses:expected[e['round']].append(e['detail'].get(field))
 if cache is None:cache={}
 for turn,identity,targets in _action_projection(db,owner,rid,pid,cache,insight).get('skills' if skill else 'cards',[]):
  groups[turn].append((identity,targets))
 # Both streams follow the same action packets. Never shift repeated uses when
 # a legacy snapshot lacks an event or the ordered IDs differ.
 matches={turn:iter(items) for turn,items in groups.items() if [item[0] for item in items]==expected[turn]}
 result=[]
 for event in uses:
  turn=event['round'];identity=event['detail'].get(field) or 0
  targets=next(matches[turn])[1] if turn in matches else []
  for t in targets:
   if not t.get('label') or t['label'].startswith('대상 #'):t['label']='대상'
  result.append({'skill_id' if skill else 'card_id':identity,'targets':targets})
 return result

def _metric_records(db,owner,rid,pid,index,insight=None,action_cache=None):
 if type(index) is not int or not 0<=index<len(METRIC_KEYS) or type(pid) is not int or not isinstance(rid,str):return None
 links=action_cache if action_cache is not None else {}
 shared=links.setdefault((owner,rid,'shared'),{})
 if 'people' not in shared:
  if not db.execute('SELECT 1 FROM personal_matches WHERE replay_id=? AND owner_id=?',(rid,owner)).fetchone():return None
  shared['people']={p['player_id']:p for p in personal.appearances(db,rid,owner)}
 people=shared['people']
 if insight is None:
  if 'insight' not in shared:shared['insight']=personal.match_insights(db,rid,owner) or {}
  insight=shared['insight']
 participant=next((p for p in (insight or {}).get('participants',[]) if p['player_id']==pid),None)
 title=metric_rows({})[index][0];key=METRIC_KEYS[index];rows=[];row_chips=[]
 if key=='shop_visits':
  shops=(participant or {}).get('shops')
  card_name=card_names.resolver(db)
  names={identity:p.get('name') for identity,p in people.items()}
  details=[];visuals=[];balances=shop_transfer_balances(insight)
  def shop_person(identity):
   person=people.get(identity,{})
   return {'hero_id':person.get('hero_id',0),'standing_painting_id':person.get('standing_painting_id',0),'name':person.get('name') or '참가자 #'+str(identity)}
  for visit_number,visit in enumerate(shops or [],1):
   candidates=' / '.join(card_name(i) for i in visit['offers'] if i>0)
   bought=visit['bought']
   actions=['구매 기록 미확인' if bought is None else '구매: '+' / '.join(card_name(i) for i in bought) if bought else '구매 없이 종료']
   for transfer in visit['transfers']:
    target=names.get(transfer['recipient']) or '참가자 #'+str(transfer['recipient'])
    amount,received=transfer['amount'],transfer['received']
    actions.append(target+'에게 '+str(amount)+'코인 전달'+(' (수령 '+str(received)+')' if received!=amount else ''))
   turn=str(visit['round'])+'턴' if visit['round'] else '턴 미확인'
   rows.append([str(visit_number)+'번째 방문 · '+turn,'카드 구매' if bought else '', '코인 전달' if visit['transfers'] else ''])
   details.append(['후보: '+(candidates or '미확인'),*actions])
   ids=list(dict.fromkeys([i for i in visit['offers'] if i>0]+[i for i in (bought or []) if i>0]))
   visuals.append({'cards':[{'definition_id':i,'name':card_name(i),'status':'구매 여부 미확인' if bought is None else '구매' if i in bought else '미구매'} for i in ids],
    'purchase_summary':actions[0], 'transfers':[{'sender':shop_person(pid),'recipient':shop_person(t['recipient']),'amount':t['amount'],'received':t['received'],**balances.get((pid,visit_number-1,ti),{})} for ti,t in enumerate(visit['transfers'])]})
  total=len(rows);pages=max(1,(total+7)//8)
  note='종료 기록이 확인된 방문입니다.' if shops else '상점 방문 기록이 없습니다.' if shops==[] else '상점 방문 기록을 확인하려면 리플레이 재분석이 필요합니다.'
  return {'replay_id':rid,'player_id':pid,'metric':index,'title':title,'page':0,'pages':pages,'total':total,'rows':rows,'shop_details':details,'shop_visuals':visuals,'note':note}
 if key=='chip_selection_events' and (participant or {}).get('chips',{}).get('version',0)>=3:
  panel=personal.chips.panel([participant['chips']],1,rid,title,db=db,match=True);items=panel['items']
  total=len(items);pages=max(1,(total+7)//8);visible=items
  average=metric_rows(participant['totals'])[index][2]
  return {'replay_id':rid,'player_id':pid,'metric':index,'title':title,'turn_average':average if average not in ('','-',None) else None,'page':0,'pages':pages,'total':total,'rows':[[item['turn_label'],item['name']+(' · '+item['acquisition_label'] if item.get('acquisition_label') else '')] for item in visible],'row_chips':[{'kind':'chip','definition_id':item['chip_id'],'name':item['name'],'rarity':item['rarity']} for item in visible],'row_chip_selections':[0 if item.get('acquisition_only') else item['selection_id'] for item in visible],'note':'선택 기록의 행을 누르면 후보와 최종 선택을 확인할 수 있습니다. 전원 지급과 칩 보상은 획득 턴·출처만 표시합니다.'}
 kinds={'turns':'턴 시작','deaths':'사망','npc_last_hits':'NPC 마지막 공격','effect_cards':'효과 카드','battle_cards':'전투 카드','skills':'스킬','chip_selection_events':'칩 선택 응답','dice_events':'주사위','movement_distance':'이동','damage_dealt':'가한 피해','damage_taken':'HP 변화','max_battle_damage':'전투 피해','transferred_gold':'골드 전달','received_gold':'골드 변화','gold_increase':'골드 변화','gold_decrease':'골드 변화','gold_changes':'골드 변화','hp_increase':'HP 변화','hp_decrease':'HP 변화'}
 kinds['ally_support']='아군 지원'
 if 'references' not in shared:
  shared['references']=(game_catalog.hero_names(db),game_catalog.names('monsters',db),card_names.resolver(db),
   game_catalog.names('buffs',db),game_catalog.names('skills',db),game_catalog.names('chips',db),
   game_catalog.names('lands',db),game_catalog.event_resolver(db),game_catalog.names('buildings',db))
 heroes,monsters,card_name,buff_names,skill_names,chip_names,land_names,event_name,building_names=shared['references']
 reasons={1:'스킬',2:'카드',3:'이벤트',5:'운명',6:'점술',7:'버프',8:'지역 버프',9:'칸 효과',10:'폭탄 기절',11:'턴 보상',12:'전투',13:'상점 열기',14:'상점 구매',15:'맵 이벤트',16:'턴 종료',17:'칩 선택',18:'미션',19:'현상금 처치',20:'현상금 방어',21:'보스 합체',22:'방 조건',23:'럭키스타'}
 def transfer_difference(value):
  paid=value.get('amount',0);received=value.get('received',paid);delta=received-paid
  if not delta:return ''
  return ' · '+('추가 획득 +' if delta>0 else '수령 차이 ')+str(delta)+'코인 (원인 미확인)'
 def reason(detail,event=None):
  if detail.get('revival'):return '부활'
  if detail.get('cure_healing'):return '버프 효과 · '+buff_names.get(detail['cure_healing']['definition_id'],'이름 미확인 #'+str(detail['cure_healing']['definition_id']))
  if detail.get('kill_reward'):
   reward=detail['kill_reward'];heroes=reward.get('hero_ids') or [reward['hero_id']]
   names=' / '.join(monsters.get(hero,'이름 미확인 #'+str(hero)) for hero in heroes)
   return '처치 보상 · '+names+(' (동일 금액 대상 묶음)' if len(heroes)>1 else '')
  if detail.get('transfer'):return '코인 송금' if detail['transfer']['direction']=='sent' else '코인 지원 받음'
  code=detail.get('cause_type');label=reasons.get(code,'원인 미확인')
  if label=='원인 미확인':label={1:'스킬',2:'카드',3:'운명',4:'점술',5:'이벤트',6:'칸 효과',7:'전투',8:'버프',9:'소환물',10:'칩 효과',11:'맵 이벤트'}.get(detail.get('damage_type'),'원인 미확인')
  if label=='원인 미확인' and detail.get('star_change') in ('reward','cost'):label='스타 보상' if detail['star_change']=='reward' else '스타 상승 비용'
  if code==24:
   name=building_names.get(detail.get('cause_id'))
   label='건물 효과'+(' · '+name if name else ' · 이름 미확인 #'+str(detail.get('cause_id',0)))
  if code in (3,15):
   event_title=event_name(detail.get('cause_id'),code)
   if event_title:label+=' · '+event_title
  if code==12 and event:
   opponent=event.get('opponent')
   if opponent and opponent.get('entity'):label+=' · '+target_label(opponent)
   elif event.get('entity') and event.get('entity_id')!=pid:label+=' · '+entity_label(event)
  if code==1 and skill_names.get(detail.get('cause_id')):label+=' · '+skill_names.get(detail['cause_id'])
  if code==17 and chip_names.get(detail.get('cause_id')):label='칩 효과 · '+chip_names.get(detail['cause_id'])
  if code==9 and detail.get('land'):
   land=detail['land'];name=land_names.get(land.get('land_type')) if land.get('land_type') is not None else None
   label='발판 효과'+(' · '+name if name else ' · 종류 미확인')
  if code==7 and detail.get('buff'):
   buff=detail['buff'];name=buff_names.get(buff['definition_id'],'');source=buff['source_type'];identity=buff['source_id'];origin=''
   if source==1 and skill_names.get(identity):origin='스킬 · '+skill_names.get(identity)
   elif source==2:origin='카드 · '+card_name(identity)
   elif source==6:origin='칩 · '+chip_names.get(identity,'이름 미확인 #'+str(identity))
   label='버프 효과'+(' · '+name if name else '')+(' · '+origin if origin else '')
   if detail.get('modifier_expired'):label+=' · 중첩 소진'
  if code==14 and detail.get('purchase_card_ids'):
   from collections import Counter
   purchased=Counter(detail['purchase_card_ids']);label+=' · '+', '.join(card_name(id)+((' ×'+str(count)) if count>1 else '') for id,count in purchased.items())
  if code==2 and detail.get('cause_id'):label+=' · '+card_name(detail['cause_id'])
  return label
 def entity_label(event):
  entity=event.get('entity');identity=event.get('entity_id',0)
  if not entity:return '원인 미확인' if not identity else '상대 미확인'
  hid=entity['hero_id'];name=(monsters if entity['kind']=='npc' else heroes).get(hid,'이름 미확인 #'+str(hid))
  person=people.get(identity)
  return (person.get('name','')+' · ' if person and person.get('name') else '')+name
 def target_label(target):
  identity=target.get('id');entity=target.get('entity')
  if identity==pid:return '자신'
  if not entity:return '대상 미확인'
  hid=entity['hero_id'];name=(monsters if entity['kind']=='npc' else heroes).get(hid,'이름 미확인 #'+str(hid));person=people.get(identity)
  return (person.get('name','')+' · ' if person and person.get('name') else '')+name
 damage_rows=[]
 def damage_row(event,position=None):
  d=event['detail'];taken=key in ('damage_taken','deaths')
  before=d.get('before' if taken else 'hp_before');after=d.get('after' if taken else 'hp_after')
  amount=before-after if key=='damage_taken' else d.get('damage_value',d.get('amount'))
  other=d.get('source' if taken else 'target') or event.get('entity_id')
  cause=d.get('cause_type');identity=d.get('cause_id')
  caption=reason(d,event)
  item={'amount':amount,'before':max(0,before) if before is not None else None,'after':max(0,after) if after is not None else None,'source':caption,'other':entity_label(event) if event.get('entity') else ''}
  if cause==12:
   item['source']='전투'
   if not item['other']:item['other']=caption
   # Use the same encounter as the battle list, starting on the exact hit phase.
   matches=[]
   for bi,b in enumerate(participant.get('battles') or []):
    if b.get('round')!=event.get('round'):continue
    for pi,phase in enumerate(b['phases']):
     if not identity or phase.get('battle_id')!=identity:continue
     attacker=phase['attacker']['player_id'];defender=phase['defender']['player_id']
     if (attacker,defender)!=((other,pid) if taken else (pid,other)):continue
     if not any(h['before']==before and h['after']==after for h in phase.get('hits',[])):continue
     matches.append((bi,pi,phase))
   if len(matches)==1:
    bi,pi,phase=matches[0];battle_key=(owner,rid,pid,METRIC_KEYS.index('battle_cards'))
    if battle_key not in links:links[battle_key]=_metric_records(db,owner,rid,pid,battle_key[-1],insight,links)
    battle=links[battle_key]['battle_details'][bi]
    item.update(battle=battle,phase=pi,other=battle['opponent_name'],source='반격' if phase.get('counter') else '선공')
    if phase.get('defeated') and before>0 and after<=0:item['result_label']='처치당함' if taken else '처치'
  elif cause in (1,2) and identity:
   if cause==2:item['card_id']=identity
   actor=other if taken else pid;victim=pid if taken else other
   if key=='deaths' and not actor:actor=d.get('actor')
   if actor and (actor in people or key=='deaths') and victim and before is not None and after is not None:
    actions=_action_projection(db,owner,rid,actor,links,insight)
    candidates=[]
    for turn,definition,targets in actions.get('skills' if cause==1 else 'cards',[]):
     if turn!=event.get('round') or definition!=identity:continue
     for t in targets:
      if t['player_id']==victim and t.get('hp_before') in (before,d.get('action_before',before)) and t.get('hp_after')==after:
       candidates.append((targets,t))
    if len(candidates)==1:
     targets,t=candidates[0];item['targets']=targets
     if t.get('defeated'):
      label='처치당함' if taken and actor!=victim else t.get('result_label') or '처치'
      item['result_label']=label
      item['targets']=[{**u,'result_label':label} if u is t else u for u in targets]
   if not item.get('targets') and d.get('effect_targets'):
    # Passive effects and movement hits are outside the normal use window.
    if any(t['player_id']==victim and t.get('hp_after')==after and t.get('defeated') for t in d['effect_targets']):
     item['targets']=d['effect_targets']
   if not item.get('targets') and key in ('damage_taken','damage_dealt'):
    own=_action_projection(db,owner,rid,pid,links,insight)
    packet=own.get('damage_packets',{}).get(position,[])
    target=next((t for t in packet if t['player_id']==victim and 'hp_before' in t),None)
    # Unchanged HP is absent from the change packet. Match the immediately
    # preceding use by ordinal, including repeated casts of the same card.
    if not taken and before is not None and before==after and amount:
     kind,field=('스킬','skill_id') if cause==1 else ('효과 카드','definition_id')
     timeline=participant['timeline']
     positions=[i for i,e in enumerate(timeline) if e['round']==event['round'] and e['kind']==kind and e['detail'].get(field)==identity]
     uses=[ts for turn,definition,ts in own.get('skills' if cause==1 else 'cards',[])
           if turn==event.get('round') and definition==identity]
     start=position-1
     while start>=0 and timeline[start]['kind']=='가한 피해' and timeline[start]['detail'].get('cause_id')==identity and timeline[start]['detail'].get('cause_type')==cause:start-=1
     if start in positions and len(uses)==len(positions) and event.get('entity'):
      packet=uses[positions.index(start)]
      target=next((t for t in packet if t['player_id']==victim),None)
      if target is None:
       target={'player_id':victim,'hero_id':event['entity']['hero_id'],'label':item['other'],'notes':[]}
       packet=[*packet,target]
    if target:
     notes=list(target.get('notes',[]))
     if before==after:notes.append('HP 변화 없음')
     elif (target['hp_before'],target['hp_after'])!=(before,after):
      notes.append('연속 타격 합계 '+str(target['damage'])+' · HP '+str(target['hp_before'])+' → '+str(target['hp_after']))
     if taken and item['other']:notes.append('출처 · '+item['other'])
     if taken and cause==2 and not actor:
      # The target is known, but a card effect can trigger without a use.
      matches=[ts for turn,definition,ts in own.get('cards',[]) if turn==event['round'] and definition==identity
               and any(t['player_id']==pid and t.get('hp_before')==before and t.get('hp_after')==after for t in ts)]
      if len(matches)==1:
       packet=matches[0];target=next(t for t in packet if t['player_id']==pid)
       notes=list(target.get('notes',[]))
      else:notes.append('카드 효과 발동')
     # Each row represents one hit. Only the lethal hit carries its result.
     defeated=bool(after<=0 and (target.get('defeated') or any(
       h.get('target')==victim and h.get('cause_type')==cause and h.get('cause_id')==identity
       and h.get('hp_before')==before and h.get('hp_after')==after and participant['timeline'][i]['round']==event['round']
       for i,h in own.get('knockouts',{}).items())))
     label=('처치' if not taken else '처치당함' if actor and actor!=pid else '기절') if defeated else ''
     current={**target,'hp_before':before,'hp_after':after,'damage':max(0,before-after),'notes':notes,'defeated':defeated,'result_label':label}
     item.update(targets=[current,*[t for t in packet if t is not target]],result_label=label)
  # Environmental and shared damage can have a known victim but no duel.
  # Preserve the actual victim and the HP cap, including overkill.
  if not item.get('battle') and not item.get('targets') and before is not None and after is not None:
   victim=pid if taken else other
   person=people.get(victim) or {}
   hero=person.get('hero_id')
   if not taken and not hero:hero=(event.get('entity') or {}).get('hero_id')
   maximum=d.get('hp_max_before');new_max=d.get('hp_max_after')
   if victim and hero and maximum and new_max:
    label=((person.get('name') or '')+' · '+heroes.get(hero,'')).strip(' ·') if taken else item['other']
    notes=['최대 HP '+str(maximum)+(' → '+str(new_max) if new_max!=maximum else '')]
    if taken and item['other']:notes.append('출처 · '+item['other'])
    item['targets']=[{'player_id':victim,'hero_id':hero,'standing_painting_id':person.get('standing_painting_id') or 0,
     'label':label,'hp_before':max(0,before),'hp_after':max(0,after),'damage':max(0,max(0,before)-max(0,after)),'notes':notes}]
  return item
 if key=='battle_cards' and 'battles' in (participant or {}):
  battles=[]
  buff_catalog=(game_catalog.load(db) or {}).get('buffs',{})
  def side_view(side,attacking,bid):
   identity=side['player_id'];person=people.get(identity) or {};hero=side.get('hero_id',0)
   name=(heroes if identity in people else monsters).get(hero,'이름 미확인 #'+str(hero))
   stat='attack' if attacking else 'defense';base=side.get('base_'+stat);final=side.get(stat);dice=side.get('dice_applied');face=side.get('dice_face')
   items=_battle_cards_for_display(db,rid,bid,side,attacking,card_name)
   regular=[c for c in items if not c.get('effect_label')]
   card_total=sum(c['bonus'] for c in regular) if all(c.get('bonus') is not None for c in regular) else None
   applied=sum(c.get('applied_attack',0) for c in items) if base is not None else 0
   if applied:base-=applied
   signed=lambda n:('+' if n>=0 else '')+str(n)
   parts=[('공격' if attacking else '방어')+' 기본 '+(str(base) if base is not None else '?')]
   if side.get('dodge'):parts.append('회피 눈 '+str(face) if face is not None else '회피 눈 미확인')
   else:parts.append('주사위 '+signed(dice)+(' (눈 '+str(face)+')' if face!=dice else '') if dice is not None else '주사위 미확인')
   if applied:parts.append('깨물기 '+signed(applied))
   if regular:parts.append('카드 '+signed(card_total) if card_total is not None else '카드 보정 미확인')
   if not side.get('dodge') and None not in (base,final,dice,card_total):
    extra=final-base-dice-card_total-applied
    if extra:parts.append('추가 적용 '+signed(extra))
   formula=' · '.join(parts)+' → 최종 '+(str(final) if final is not None else '?')
   buff_items=[]
   for buff in side.get('buffs',[]):
    definition=buff['definition_id'];entry=buff_catalog.get(definition,{})
    if entry.get('visible') is False or (buff.get('progress',0)==0 and entry.get('show_zero') is False):continue
    buff_items.append({**buff,'name':entry.get('name') or '버프 #'+str(definition),'show_count':buff.get('progress',0)>0})
   for key,value in side.get('properties',{}).items():
    if value<=0:continue
    matches=[entry for entry in buff_catalog.values() if entry.get('property_key')==key]
    entry=matches[0] if len(matches)==1 else {};definition=entry.get('id',0)
    buff_items.append({'definition_id':definition,'name':entry.get('name') or ('치유 중첩' if key=='CureCount' else '상태 · '+key),'progress':value,'show_count':True,'property_key':key})
   chip_items=[{**c,'name':chip_names.get(c['definition_id'],'칩 #'+str(c['definition_id']))} for c in side.get('chips',[])]
   return {**side,'base_attack':base if attacking else side.get('base_attack'),'chips':chip_items,'buffs':buff_items,'formula':formula,'name':(person.get('name','')+' · ' if person.get('name') else '')+name,'cards':items}
  for encounter in participant['battles']:
   phases=[];own_cards=[]
   for phase in encounter['phases']:
    attack=side_view(phase['attacker'],True,phase['battle_id']);defend=side_view(phase['defender'],False,phase['battle_id']);own_attack=attack['player_id']==pid
    dodge_result=None
    if defend.get('dodge'):
     af=attack.get('dice_face') if phase.get('attack_rolled') else None
     df=defend.get('dice_face');dodge_result=dodge_comparison(af,df)
     defend['formula']='공격 눈 '+(str(af) if af is not None else '?')+' / 회피 눈 '+(str(df) if df is not None else '?')+' → '+('회피 성공 · 피해 0' if dodge_result is True else '회피 실패' if dodge_result is False else '회피 판정 미확인')
    own,other=(attack,defend) if own_attack else (defend,attack)
    own_cards.extend(own['cards'])
    hits=phase.get('hits',[]);defeated=phase.get('defeated',False)
    status='공격 실행 확인' if phase['attack_rolled'] else '공격 실행 미확인'
    if hits:
     damage=sum(h['damage'] for h in hits);hp_loss=sum(h['hp_loss'] for h in hits)
     status='전투 피해 '+str(damage)+' · HP 감소 '+str(hp_loss)
     if len(hits)==1 and not defend.get('dodge'):
      nominal=max(0,attack['attack']-defend['defense']);difference=damage-nominal
      status='공격−방어 '+str(nominal)+' → 피해 '+str(damage)+((' (보정 차이 '+('+' if difference>=0 else '')+str(difference)+')') if difference else '')
    if defend.get('dodge'):
     status=('회피 성공' if dodge_result is True else '회피 실패' if dodge_result is False else '회피 판정 미확인')+' · '+status
    if defeated:status+=' · 처치!'
    phases.append({'battle_id':phase['battle_id'],'counter':phase['counter'],'attack_rolled':phase['attack_rolled'],'defeated':defeated,'status':status,'own_attacker':own_attack,'own':own,'other':other})
   turn=str(encounter['round'])+'턴' if encounter.get('round') else '턴 미확인'
   other=phases[0]['other']
   battles.append({'turn':turn,'opponent_name':other['name'],'hero_id':other['hero_id'],'standing_painting_id':other['standing_painting_id'],'cards':own_cards,'phases':phases,'result_label':battle_result_label(phases)})
  total=len(battles)
  return {'replay_id':rid,'player_id':pid,'metric':index,'title':title,'page':0,'pages':max(1,(total+7)//8),'total':total,'rows':[[b['turn'],b['opponent_name']] for b in battles],'battle_details':battles,'note':''}
 if key=='battle_cards':
  battles=[];groups={}
  for sequence,event in enumerate((participant or {}).get('timeline',[])):
   if event['kind']!='전투 카드':continue
   d=event['detail'];opponent=event.get('opponent') or {};entity=opponent.get('entity') or {}
   battle_id=d.get('battle_id');identity=opponent.get('id') or d.get('opponent_id',0)
   # Never combine unknown battle IDs merely because the turn/opponent matches.
   group=(event.get('round'),battle_id,identity) if battle_id else ('unknown',sequence)
   if group not in groups:
    person=people.get(identity) or {};turn=str(event['round'])+'턴' if event.get('round') else '턴 미확인'
    opponent_name=target_label(opponent) if entity else '전투 상대 미확인'
    item={'turn':turn,'opponent_name':opponent_name,'hero_id':entity.get('hero_id',0),'standing_painting_id':person.get('standing_painting_id',0),'cards':[]}
    groups[group]=item;battles.append(item)
   definition=d.get('definition_id') or 0
   groups[group]['cards'].append({'definition_id':definition,'name':card_name(definition) if definition else '카드명 연결 미확인','bonus':d.get('card_bonus')})
  total=len(battles)
  return {'replay_id':rid,'player_id':pid,'metric':index,'title':title,'page':0,'pages':max(1,(total+7)//8),'total':total,'rows':[[b['turn'],b['opponent_name']] for b in battles],'battle_details':battles,'note':''}
 for position,event in enumerate((participant or {}).get('timeline',[])):
  if event['kind']!=kinds.get(key):continue
  d=event['detail'];text=event['kind']
  if d.get('not_applied'):continue
  if key=='received_gold' and (d.get('transfer') or {}).get('direction')!='received':continue
  if key=='max_battle_damage' and (not participant or d.get('amount')!=participant['totals'].get('max_battle_damage')):continue
  if key=='deaths':text=entity_label(event)+'에게 기절' if event.get('entity') else (reason(d,event) if d.get('cause_type') else entity_label(event))+' · 기절'
  elif key in ('damage_taken','gold_increase','gold_decrease','gold_changes','hp_increase','hp_decrease'):
   delta=d.get('after',0)-d.get('before',0);increase=key.endswith('increase')
   if key=='gold_changes':
    if not delta:continue
   elif (increase and delta<=0) or (not increase and delta>=0):continue
   text=hp_change_text(d.get('before',0),d.get('after',0),d) if key in ('damage_taken','hp_increase','hp_decrease') else str(d.get('before',0))+' → '+str(d.get('after',0))+' ('+('+' if delta>0 else '')+str(delta)+')'
   text+=' · '+reason(d,event)
   if d.get('transfer'):
    transfer=d['transfer'];text+=(' → ' if transfer['direction']=='sent' else ' ← ')+target_label(event['transfer_party'])
    if transfer.get('received',transfer['amount'])!=transfer['amount']:text+=' · 지불 '+str(transfer['amount'])+' / 수령 '+str(transfer['received'])+'코인'+transfer_difference(transfer)
   if key=='damage_taken' and event.get('entity') and d.get('cause_type')!=12:text+=' · '+entity_label(event)
  elif key in ('damage_dealt','max_battle_damage'):
   value=d.get('damage_value',d.get('amount',0));text=entity_label(event)+' · '+str(value)+' 피해'
   if 'hp_before' in d and 'hp_after' in d:
    text+=' · '+hp_change_text(d['hp_before'],d['hp_after'],d)
   text+=' · '+reason(d,event)
  elif key=='received_gold':
   transfer=d['transfer'];received=transfer.get('received',transfer['amount'])
   before,after=d.get('before'),d.get('after')
   if type(before) is int and type(after) is int and after-before==received:
    text=f'{before} → {after} (+{received}) · '+target_label(event['transfer_party'])+'에게서 지원받음'
   else:
    text=target_label(event['transfer_party'])+'에게서 '+str(received)+'코인 지원받음'
   if transfer.get('source')=='skill':text+=' · 스킬 전달'
  elif key=='transferred_gold':
   # Both shop and skill debits are emitted immediately before the transfer.
   previous=participant['timeline'][position-1] if position else {}
   debit=previous.get('detail',{});link=debit.get('transfer') or {}
   before,after=debit.get('before'),debit.get('after')
   paid=d.get('amount',0);received=d.get('received',paid)
   if (previous.get('kind')=='골드 변화' and previous.get('round')==event.get('round') and not debit.get('not_applied')
       and link.get('direction')=='sent' and link.get('counterpart')==d.get('target')
       and link.get('source','shop')==d.get('source','shop') and link.get('received',paid)==received
       and type(before) is int and type(after) is int and before-after==paid==link.get('amount')):
    text=f'{before} → {after} (-{paid}) · '+entity_label(event)+'에게 송금'
    if received!=paid:text+=f' · 수령 {received}코인'
   else:text=entity_label(event)+f' · 지불 {paid} / 수령 {received}코인'
   text+=(' · 스킬 전달' if d.get('source')=='skill' else '')+transfer_difference(d)
  elif key=='movement_distance':text=str(d.get('distance',0))+'칸 이동'
  elif key=='dice_events':text=move_dice_text(d)
  elif key=='chip_selection_events':
   chip=d.get('relic_id',0);name=chip_names.get(chip,'이름 미확인 #'+str(chip));text=name+(' · 재추첨' if d.get('is_reroll') else '')
   row_chips.append({'kind':'chip','definition_id':chip,'name':name,'rarity':game_catalog.metadata('chips',db).get(chip,{}).get('rarity',0)})
  elif key=='skills':text=skill_names.get(d.get('skill_id')) or '스킬 사용'
  elif key=='ally_support':
   text=('스킬 · '+skill_names[d['skill_id']] if skill_names.get(d.get('skill_id')) else '스킬 사용') if d.get('support_kind')=='skill' else card_name(d.get('definition_id',0))
   text+=' → '+', '.join(target_label(target) for target in event.get('targets',[]))
  elif key=='npc_last_hits':
   hid=d.get('target_hero_id',0);text=monsters.get(hid,'이름 미확인 #'+str(hid))+' 마지막 공격'
  elif key in ('effect_cards','battle_cards'):text=card_name(d['definition_id']) if d.get('definition_id') else '카드명 연결 미확인'
  if key in ('deaths','npc_last_hits') and 'hp_before' in d and 'hp_after' in d:
   text+=' · '+hp_change_text(d['hp_before'],d['hp_after'],d)
  if key in ('effect_cards','skills') and event.get('targets'):text+=' → '+', '.join(target_label(target) for target in event['targets'])
  if key=='battle_cards':
   if event.get('opponent',{}).get('id'):text+=' · 전투 상대: '+target_label(event['opponent'])
   if 'card_bonus' in d:text+=' · 카드 보너스 '+('+' if d['card_bonus']>=0 else '')+str(d['card_bonus'])
  if key in ('damage_dealt','damage_taken','max_battle_damage'):damage_rows.append(damage_row(event,position))
  if key in ('deaths','npc_last_hits'):
   hit=_action_projection(db,owner,rid,pid,links,insight).get('knockouts',{}).get(position,{})
   detail={**hit,**d};source={**event,'detail':detail}
   if hit and key=='npc_last_hits':
    for prev in reversed(participant['timeline'][:position]):
     if prev['round']!=event['round']:break
     if prev['kind']!='가한 피해' or prev['detail'].get('target')!=hit['target']:continue
     if all(prev['detail'].get(k)==hit[k] for k in ('hp_before','hp_after','cause_type','cause_id')):
      detail={**detail,**prev['detail']};source['detail']=detail
     break
   if key=='deaths':
    detail.update(before=detail.get('hp_before'),after=detail.get('hp_after'),source=d.get('killer_id'))
    label='처치당함' if d.get('killer_id') not in (None,0,pid) else '기절'
   else:
    source.update(entity_id=detail.get('target'),entity={'kind':'npc','hero_id':hid})
    label='처치'
   item=damage_row(source)
   item['result_label']=label
   if item.get('targets'):
    victim=pid if key=='deaths' else detail.get('target')
    item['targets']=[{**t,'result_label':label} if t['player_id']==victim else t for t in item['targets']]
   damage_rows.append(item)
  rows.append([str(event['round'])+'턴' if event.get('round') else '턴 미확인',text])
 if key=='movement_distance':
  per_turn={}
  for event in (participant or {}).get('timeline',[]):
   if event['kind']=='이동':
    turn=event.get('round');per_turn[turn]=per_turn.get(turn,0)+event['detail'].get('distance',0)
  rows=[[str(turn)+'턴' if turn is not None else '턴 미확인 합계','총 '+str(distance)+'칸 이동'] for turn,distance in per_turn.items()]
 if key in ('gold_increase','gold_changes') and participant and 'starting_gold' in participant['totals']:
  totals=participant['totals'];initial=totals.get('starting_gold');observed=totals.get('gold_change_increase',0)
  if initial is not None:rows.insert(0,['시작','시작 코인 +'+str(initial)+'코인'])
  official=totals.get('gold_increase')
  if official is not None:
   difference=official-observed-(initial or 0)
   if difference:rows.append(['집계 차이','결과창 집계 차이 '+('+' if difference>0 else '')+str(difference)+'코인 (세부 원인 미확인)'])
 total=len(rows);pages=max(1,(total+7)//8)
 note=''
 if participant is None or 'timeline' not in participant:note='세부 기록 분석이 필요합니다. 리플레이가 남아 있으면 백그라운드에서 보완합니다.'
 elif key=='ally_support':note='아군에게 사용한 스킬과 효과 카드 기록입니다.'
 elif key=='transferred_gold':
  confirmed=sum(e['detail'].get('amount',0) for e in participant.get('timeline',[]) if e['kind']=='골드 전달');settled=participant['totals'].get('transferred_gold_settlement',participant['totals'].get('transferred_gold'))
  note='확인된 지불액 '+str(confirmed)+'코인 · 결과 전달 합계 '+(str(settled)+'코인' if settled is not None else '미확인')
  if settled is not None and confirmed!=settled:
   received=sum(e['detail'].get('received',e['detail'].get('amount',0)) for e in participant.get('timeline',[]) if e['kind']=='골드 전달')
   if received==settled:note+=' · 결과창은 수령액 기준, 모드는 지불액 기준입니다.'
   else:
    difference=settled-received
    note+=' · 수령액과 결과 차이 '+('+' if difference>0 else '')+str(difference)+'코인 (집계 경로 미확인)'
 elif key=='gold_changes':note='시작 코인과 획득·소모를 발생 순서로 표시합니다. 결과창 집계 차이는 실제 잔액 변화에 합산하지 않습니다.'
 elif key=='gold_increase':note='결과창의 얻은 코인입니다. 시작 코인을 포함하며, 확인되지 않은 차이는 별도로 표시합니다.'
 elif key=='max_battle_damage':note='결과창의 최대 전투 피해와 같은 금액의 전투 이벤트입니다. 같은 최댓값이 여러 번 나오면 모두 표시합니다.'
 elif key=='damage_dealt':note='피해값과 대상의 HP 변화를 함께 표시합니다. 남은 HP보다 큰 피해는 실제 HP 감소량과 다릅니다.'
 elif key=='damage_taken':note='HP 감소 내역입니다. 결과창의 받은 피해량과 같은 기준이라고 볼 수 없습니다.'
 elif not rows:note='관찰된 세부 기록이 없습니다. 최종 합계가 0이 아니라면 기록 누락 또는 집계 기준 차이일 수 있습니다.'
 average=metric_rows(participant['totals'])[index][2] if participant else None
 result={'replay_id':rid,'player_id':pid,'metric':index,'title':title,'turn_average':average if average not in ('','-',None) else None,'page':0,'pages':pages,'total':total,'rows':rows,'note':note}
 if row_chips:result['row_chips']=row_chips
 if damage_rows:result['damage_rows']=damage_rows
 if key in ('effect_cards','skills') and participant and rows:
  skill=key=='skills'
  result['skill_uses' if skill else 'card_uses']=action_results(db,owner,rid,pid,participant,skill,action_cache,insight)
 return result


def aggregate_metrics(r):
 rows=[]
 for key,label in [('damage_dealt','총 피해량 (가한 피해)'),('damage_taken','총 받은 피해량'),('deaths','기절'),('movement_distance','총 이동 거리 (칸)'),('transferred_gold','코인 송금'),('max_battle_damage','최대 전투 피해')]:
  measured=r[key+'_analyzed'];value=r[key]
  amount=number(value) if measured else '-'
  if measured and measured<r['matches']:amount+=' ('+str(measured)+'/'+str(r['matches'])+'경기)'
  rows.append([label,amount,number(r['average_'+key])])
 return rows

def card_ranking(*args,include_used=False,**kwargs):
 value=personal.cards.aggregate(*args,**kwargs)
 if not include_used:value.pop('used',None)
 value.pop('acquired',None)
 return value

def card_panel(value,key,title,db=None):
 resolve_name=card_names.resolver(db)
 panel={k:value.get(k,0) for k in ('unresolved_use','unresolved_purchase','assisted_purchase')};panel.update(key=key,title=title,analyzed=1,total=1)
 for kind in ('battle_used','effect_used','bought'):
  panel[kind]=[{'card_id':int(id),'name':resolve_name(int(id)),'count':count,'average':str(count)} for id,count in sorted(value.get(kind,{}).items(),key=lambda x:(-x[1],int(x[0])))]
 return panel

@lru_cache(maxsize=64)
def _legacy_scores(path,rid,mtime,size):
 if size>personal.replay.MAX_REPLAY_BYTES:return {}
 return personal.replay.result_from_file(path.read_bytes(),rid)

def result_awards(db,rid,mode,insight,players):
 configs=game_catalog.metadata('achievements',db)
 if not configs:return {}
 scores=insight.get('result_scores')
 if not scores and personal.replay.valid_id(rid):
  try:
   path=game_catalog.data_root(db)/'replays'/rid;stat=path.stat()
   scores=_legacy_scores(path,rid,stat.st_mtime_ns,stat.st_size)
  except (OSError,ValueError,TypeError,IndexError):return {}
 if not scores or not players or set(scores)!={str(p['player_id']) for p in players}:return {}
 # Match BattleSettlement.CalculateAchievements, including negative MoveLeast scores.
 out={p['player_id']:[] for p in players}
 for cfg in configs.values():
  rule=cfg.get('award')
  if not rule:continue
  key=rule['metric']
  if key=='Winner' and personal.mode_family(mode)!='pvp':continue
  vals={pid:scores[str(pid)].get(key) for pid in out}
  if any(type(v) is not int for v in vals.values()):continue
  peak=max(vals.values())
  if not peak:continue
  for pid,v in vals.items():
   if v==peak:out[pid].append((rule['weight'],{'name':cfg['name'],'description':rule['description'],'image':cfg['image'],'value':None if key=='Winner' else abs(v)}))
 return {pid:[entry for _,entry in sorted(items,key=lambda pair:-pair[0])[:3]] for pid,items in out.items()}

def game_detail(db,owner,rid,heroes=None,maps=None,shared=None):
 if heroes is None:heroes=game_catalog.hero_names(db)
 if maps is None:maps=game_catalog.names('maps',db)
 match=db.execute('SELECT started_at,finished_at,map_id,map_type FROM personal_matches WHERE replay_id=? AND owner_id=?',(rid,owner)).fetchone()
 played_at=match[0] or match[1]
 played_date=datetime.datetime.fromtimestamp(played_at,datetime.timezone(datetime.timedelta(hours=9))).strftime('%Y-%m-%d %H:%M') if played_at else '-'
 map_name=maps.get(match[2],'이름 미확인 #'+str(match[2])) if match[2] is not None else '맵 미확인'
 insight=personal.match_insights(db,rid,owner) or {};by_player={p['player_id']:p for p in insight.get('participants',[])}
 participants=[]
 for analysis in by_player.values():
  if 'battles' in analysis:analysis['totals']={**analysis['totals'],'battle_encounters':len(analysis['battles'])}
 appearances=personal.appearances(db,rid,owner)
 awards=result_awards(db,rid,match[3],insight,appearances)
 if shared is not None:
  shared.update(insight=insight,people={p['player_id']:p for p in appearances})
 peers=[by_player.get(v['player_id'],{}).get('totals',{}) for v in appearances]
 for person in appearances:
  pid=person['player_id'];analysis=by_player.get(pid);totals=analysis['totals'] if analysis else personal.game_totals(db,rid,owner) if pid==owner else None
  card=card_panel(analysis['cards'],rid+':'+str(pid),person.get('name','')+' · 이 경기 카드 순위',db=db) if analysis else None
  if card is not None:card['chips']=personal.chips.panel([analysis['chips']] if analysis.get('chips') else [],1,rid+':'+str(pid),person.get('name','')+' · 이 경기에서 선택한 칩',db=db,match=True)
  if card is not None:card['dice']=personal.dice.panel([analysis['dice']] if analysis.get('dice') else [],1)
  participants.append({**person,'awards':awards.get(pid,[]),'hero_name':heroes.get(person['hero_id'],str(person['hero_id'])),'own':pid==owner,'available':totals is not None,'rows':metric_rows(totals or {}),'best':best_metrics(totals or {},peers,pid==owner),'final_stars':(totals or {}).get('growth_final'),'cards':card})
 totals=by_player.get(owner,{}).get('totals') or personal.game_totals(db,rid,owner) or {}
 card=card_ranking(db,owner,rid=rid);card.update(key=rid,title='이 경기 카드 순위');card['chips']=personal.chips.aggregate(db,owner,rid=rid);card['chips'].update(key=rid,title='이 경기에서 선택한 칩');card['dice']=personal.dice.aggregate(db,owner,rid=rid);return {'replay_id':rid,'played_date':played_date,'map_name':map_name,'title':'경기 '+rid,'rows':metric_rows(totals),'cards':card,'participants':participants}

def profile_inputs(db,owner,*,facts=None,rounds=None):
 """Compact additive per-match facts; no replay IO and no per-filter queries."""
 heroes,maps,_=references(db);resolve_card=card_names.resolver(db)
 resolve_chip=game_catalog.resolver('chips',db);chips=game_catalog.metadata('chips',db)
 if rounds is None:rounds=personal.ending_rounds(db,owner)
 result=[]
 source='i.summary' if facts is None else 'NULL'
 rows=db.execute(f'''SELECT m.replay_id,m.hero_id,m.map_id,m.map_type,m.rank,ctx.difficulty,
 t.metrics,a.participants,c.version,c.summary,i.version,{source}
 FROM personal_matches m
 LEFT JOIN personal_match_context ctx ON ctx.replay_id=m.replay_id AND ctx.owner_id=m.owner_id
 LEFT JOIN personal_game_totals t ON t.replay_id=m.replay_id AND t.owner_id=m.owner_id
 LEFT JOIN personal_appearances a ON a.replay_id=m.replay_id AND a.owner_id=m.owner_id
 LEFT JOIN personal_card_stats c ON c.replay_id=m.replay_id AND c.owner_id=m.owner_id
 LEFT JOIN personal_match_insights i ON i.replay_id=m.replay_id AND i.owner_id=m.owner_id
 WHERE m.owner_id=? ORDER BY m.finished_at DESC,m.replay_id DESC''',(owner,))
 for rid,hero,map_id,mode,rank,difficulty,raw,appearances,cv,cr,iv,ir in rows:
  metrics=personal.normalized_totals(json.loads(raw)) if raw else {}
  participants=json.loads(appearances) if appearances else []
  positions=[j for j,p in enumerate(participants) if p.get('player_id')==owner]
  own=participants[positions[0]] if len(positions)==1 else {}
  encounters=set();seen=set()
  if own:
   for person in participants:
    identity=person.get('player_id');character=person.get('hero_id')
    if type(identity) is not int or identity<=0 or identity==owner or identity in seen:continue
    seen.add(identity)
    if type(character) is int and character>0:encounters.add(character)
  card=json.loads(cr) if cv is not None and cv>=personal.cards.VERSION and cr else None
  analysis=(facts[rid][1] if facts is not None else json.loads(ir)) if iv is not None and iv>=7 else {}
  chip=next((p.get('chips') for p in analysis.get('participants',[]) if p['player_id']==owner),None)
  chip=chip if chip and chip.get('version',0)>=1 else None
  result.append({'replay_id':rid,'hero':hero,'hero_name':heroes.get(hero,'이름 미확인 #'+str(hero)),
   'map':map_id,'map_name':maps.get(map_id,'이름 미확인 #'+str(map_id)),'mode':mode,'difficulty':difficulty,
   'family':personal.mode_family(mode),'outcome':personal.match_outcome(mode,rank),
   'nickname':own.get('name',''),'skin_hero':own.get('hero_id'),'skin':own.get('standing_painting_id'),
   'pick':positions[0] if len(positions)==1 and 1<len(participants)<=4 else -1,
   'encounters':[{'hero_id':h,'name':heroes.get(h,'이름 미확인 #'+str(h))} for h in sorted(encounters)],
   'clear_round':rounds.get(rid) if personal.mode_family(mode)=='pve' and personal.match_outcome(mode,rank)=='win' else None,
   'max_battle_damage':metrics.get('max_battle_damage'),'damage_dealt':metrics.get('damage_dealt'),
   'movement_distance':metrics.get('movement_distance'),
   'cards_analyzed':card is not None,'chips_analyzed':chip is not None,
   'cards':[{'card_id':int(k),'name':resolve_card(int(k)),'count':int(v)} for k,v in (card or {}).get('effect_used',{}).items()],
   'chips':[{'chip_id':int(k),'name':resolve_chip(int(k)),'rarity':chips.get(int(k),{}).get('rarity',0),'count':int(v)} for k,v in (chip or {}).get('choices',{}).items()]})
 return result


def make_snapshot(db,owner,mode=None,map_id=None,tab=0,page=0,hero_id=None,difficulty=None,sort_column=0,sort_descending=True,*,common=None,checkpoint=None):
 if mode is not None and personal.mode_family(mode)=='pvp':difficulty=None
 heroes,maps,modes=references(db)
 facts=common['facts'] if common else None
 rounds=common['rounds'] if common else personal.ending_rounds(db,owner)
 # Only the unfiltered tabs share totals. Filtered views reuse per-match facts.
 shared=common if common and all(v is None for v in (mode,map_id,hero_id,difficulty)) else {}
 if 'stats' not in shared:shared['stats']=personal.statistics(db,owner,mode,map_id,hero_id,difficulty,rounds=rounds)
 stats=shared['stats']
 if checkpoint:checkpoint()
 difficulty_names=game_catalog.names('difficulties',db)
 def difficulty_label(value):return '미확인' if value is None or value==-2 else difficulty_names.get(value,'난이도 '+str(value))
 observed=db.execute('SELECT m.map_type,c.difficulty FROM personal_matches m LEFT JOIN personal_match_context c ON c.replay_id=m.replay_id AND c.owner_id=m.owner_id WHERE m.owner_id=?',(owner,)).fetchall()
 pve_difficulties={value for modecode,value in observed if personal.mode_family(modecode)=='pve'}
 difficulty_options=[{'id':-1,'label':'전체 난이도'}]+[{'id':value,'label':difficulty_label(value)} for value in sorted(v for v in pve_difficulties if v is not None)]+([{'id':-2,'label':'미확인'}] if None in pve_difficulties else [])
 options=db.execute('SELECT DISTINCT map_type,map_id,hero_id FROM personal_matches WHERE owner_id=? ORDER BY map_type,map_id',(owner,)).fetchall()
 mode_options=[{'id':-1,'label':'전체 모드'}]+[{'id':v,'label':modes.get(v,f'모드 {v}'),'is_pvp':personal.mode_family(v)=='pvp'} for v in sorted({r[0] for r in options if r[0] is not None})]
 map_options=[{'id':-1,'label':'전체 맵'}]+[{'id':v,'label':maps.get(v,f'맵 {v}')} for v in sorted({r[1] for r in options if r[1] is not None})]
 hero_options=[{'id':-1,'label':'전체 캐릭터'}]+[{'id':v,'label':heroes.get(v,f'캐릭터 {v}')} for v in sorted({r[2] for r in options if r[2] is not None})]
 aggregate=stats['overall'];count=aggregate['matches'];rows=[];columns=[];detail=[];row_cards=[];history_entries=None;history_all_entries=None
 def aggregate_row(r,label,modecode):return [label,modes.get(modecode,f'모드 {modecode}'),str(r['matches']),str(r['wins']),str(r['losses']),personal.rate_label(r['win_rate']),duration(r['average_duration']),number(r['average_deaths']),str(r['movement_distance']) if r['movement_damage_analyzed']==r['matches'] else '분석 '+str(r['movement_damage_analyzed'])+'/'+str(r['matches']),str(r['damage_dealt']) if r['movement_damage_analyzed']==r['matches'] else '분석 '+str(r['movement_damage_analyzed'])+'/'+str(r['matches'])]
 profile=None
 if tab==0:
  def most_played(groups,names):
   counts={}
   for group in groups:
    entity=group['key'][0]
    if entity is not None:
     counts[entity]=counts.get(entity,0)+group['matches']
   return [{'id':entity,'name':names.get(entity,'이름 미확인 #'+str(entity)),'matches':matches}
           for entity,matches in sorted(counts.items(),key=lambda item:(-item[1],item[0]))[:3]]
  favorites=[{'hero_id':item['id'],'hero_name':item['name'],'matches':item['matches']}
             for item in most_played([group for group in stats['by_hero'] if (group['key'][0] or 0)>0],heroes)]
  nickname=''
  pick_counts=[0]*4
  encounter_counts={}
  skin_counts={}
  where='m.owner_id=?';params=[owner]
  for column,value in (('map_type',mode),('map_id',map_id),('hero_id',hero_id)):
   if value is not None:
    where+=f' AND m.{column}=?';params.append(value)
  extra,args=personal.difficulty_clause('m',difficulty)
  record_matches=db.execute('SELECT m.replay_id,m.map_type,m.rank,t.metrics FROM personal_matches m LEFT JOIN personal_game_totals t ON t.replay_id=m.replay_id AND t.owner_id=m.owner_id WHERE '+where+extra+' ORDER BY m.finished_at DESC,m.replay_id DESC',params+args).fetchall()
  record_positions=[-1]*5
  record_values=[None]*5
  for position,(rid,modecode,rank,raw) in enumerate(record_matches):
   metrics=personal.normalized_totals(json.loads(raw)) if raw else {}
   values=[None,rounds.get(rid) if personal.mode_family(modecode)=='pve' and personal.match_outcome(modecode,rank)=='win' else None,
           metrics.get('max_battle_damage'),metrics.get('damage_dealt'),metrics.get('movement_distance')]
   for index in range(1,5):
    value=values[index];previous=record_values[index]
    if value is not None and (previous is None or (value<previous if index==1 else value>previous)):
     record_values[index]=value;record_positions[index]=position
  for raw, in db.execute('SELECT a.participants FROM personal_matches m JOIN personal_appearances a ON a.replay_id=m.replay_id AND a.owner_id=m.owner_id WHERE '+where+extra+' ORDER BY m.finished_at DESC,m.replay_id DESC',params+args):
   participants=json.loads(raw)
   positions=[i for i,p in enumerate(participants) if p.get('player_id')==owner]
   if len(positions)!=1:continue
   position=positions[0]
   own=participants[position]
   character=own.get('hero_id');skin=own.get('standing_painting_id')
   if type(character) is int and character>0 and type(skin) is int and skin>0:
    counts=skin_counts.setdefault(character,{})
    counts[skin]=counts.get(skin,0)+1
   if not nickname:nickname=participants[position].get('name','')
   if 1<len(participants)<=4:pick_counts[position]+=1
   seen_players=set()
   seen_characters=set()
   for person in participants:
    player=person.get('player_id');character=person.get('hero_id')
    if type(player) is not int or player<=0 or player==owner or player in seen_players:continue
    seen_players.add(player)
    if type(character) is int and character>0 and character not in seen_characters:
     seen_characters.add(character)
     encounter_counts[character]=encounter_counts.get(character,0)+1
  for favorite in favorites:
   counts=skin_counts.get(favorite['hero_id'],{})
   # Rows are newest first; equal counts retain the most recently used skin.
   favorite['standing_painting_id']=max(counts,key=counts.get) if counts else 0
  profile={'nickname':nickname,'matches':count,'favorites':favorites,
           'win_rates':['PvE '+personal.rate_label(stats['by_family']['pve']['win_rate']),
                        'PvP '+personal.rate_label(stats['by_family']['pvp']['win_rate'])],
           'average_stars':number(aggregate['average_growth_final']),
           'star_samples':aggregate['growth_final_analyzed'],
           'records':[[label,number(aggregate[key])+(unit if aggregate[key] is not None else '')]
                      for label,key,unit in [('평균 클리어','average_clear_round','턴'),('최단 클리어','fastest_clear_round','턴'),
                                             ('최고 전투 피해','peak_max_battle_damage',''),('최고 총 피해','peak_damage_dealt',''),
                                             ('최대 이동','peak_movement_distance','칸')]],
           'favorite_maps':most_played(stats['by_map'],maps),
           'encounters':[{'hero_id':character,'name':heroes.get(character,'이름 미확인 #'+str(character)),'count':amount}
                         for character,amount in sorted(encounter_counts.items(),key=lambda item:(-item[1],item[0]))[:3]],
           'pick_counts':pick_counts,'record_positions':record_positions}
 elif tab in (1,2,4):
  columns=['난이도' if tab==4 else '항목','모드','경기','승','패','승률','평균 시간','평균 기절','이동 합계','피해 합계']
  groups=stats['by_difficulty' if tab==4 else 'by_map' if tab==1 else 'by_hero']
  if tab==4:groups=sorted(groups,key=lambda r:(r['key'][-1],r['key'][0] is None,r['key'][0] or 0))
  for r in groups:
   if checkpoint:checkpoint()
   key=r['key']
   label=('-' if personal.mode_family(key[-1])!='pve' else difficulty_label(key[0])) if tab==4 else (maps if tab==1 else heroes).get(key[0],str(key[0]))
   rows.append(aggregate_row(r,label,key[-1]))
   group_difficulty=((-2 if key[0] is None else key[0]) if personal.mode_family(key[-1])=='pve' else None) if tab==4 else difficulty
   card=card_ranking(db,owner,mode=key[-1],map_id=key[0] if tab==1 else map_id,hero_id=key[0] if tab==2 else hero_id,difficulty=group_difficulty)
   card['basic_rows']=aggregate_metrics(r)
   card.update(key=str(tab)+':'+str(tuple(key)),title=(label+' · '+modes.get(key[-1],str(key[-1])))+' 카드 순위');card['chips']=personal.chips.aggregate(db,owner,mode=key[-1],map_id=key[0] if tab==1 else map_id,hero_id=key[0] if tab==2 else hero_id,difficulty=group_difficulty,facts=facts);card['chips'].update(key=card['key'],title=card['title'].replace('카드 순위','선택한 칩'));card['dice']=personal.dice.aggregate(db,owner,mode=key[-1],map_id=key[0] if tab==1 else map_id,hero_id=key[0] if tab==2 else hero_id,difficulty=group_difficulty,facts=facts);row_cards.append(card)
 else:
  columns=['시각 (KST)','캐릭터','맵','모드','난이도','결과','경기 시간','종료 라운드','기절']
  final_rounds=rounds
  difficulties=game_catalog.names('difficulties',db)
  contexts=dict(db.execute('SELECT replay_id,difficulty FROM personal_match_context WHERE owner_id=?',(owner,)))
  where='owner_id=?';params=[owner]
  if mode is not None:where+=' AND map_type=?';params.append(mode)
  if map_id is not None:where+=' AND map_id=?';params.append(map_id)
  if hero_id is not None:where+=' AND hero_id=?';params.append(hero_id)
  extra,args=personal.difficulty_clause('personal_matches',difficulty);where+=extra;params+=args
  history=[];history_all_entries=[]
  for rid,finished,hero,mapcode,modecode,rank,seconds,deaths in db.execute('SELECT replay_id,finished_at,hero_id,map_id,map_type,rank,duration,deaths FROM personal_matches WHERE owner_id=? ORDER BY finished_at DESC,replay_id DESC',[owner]):
   stamp=datetime.datetime.fromtimestamp(finished,datetime.timezone(datetime.timedelta(hours=9))).strftime('%m-%d %H:%M') if finished else '-'
   deaths=(personal.game_totals(db,rid,owner) or {}).get('deaths')
   row=[stamp,heroes.get(hero,str(hero)),maps.get(mapcode,str(mapcode)),modes.get(modecode,str(modecode)),('-' if personal.mode_family(modecode)=='pvp' else difficulties.get(contexts[rid],'난이도 '+str(contexts[rid])) if contexts.get(rid) is not None else '미확인'),personal.result_label(modecode,rank),duration(seconds),str(final_rounds[rid])+'R' if rid in final_rounds else '-',number(deaths)]
   difficulty_value=contexts.get(rid) if personal.mode_family(modecode)=='pve' else None
   outcome={'win':0,'loss':1}.get(personal.match_outcome(modecode,rank))
   keys=[finished or None,row[1] if hero is not None else None,row[2] if mapcode is not None else None,
         row[3] if modecode is not None else None,difficulty_value,outcome,seconds,final_rounds.get(rid),deaths]
   history_all_entries.append({'replay_id':rid,'row':row,'sort_values':keys,
    'mode':modecode,'map':mapcode,'hero':hero,'difficulty':contexts.get(rid),
    'family':personal.mode_family(modecode),'outcome':personal.match_outcome(modecode,rank)})
   if mode is not None and modecode!=mode:continue
   if map_id is not None and mapcode!=map_id:continue
   if hero_id is not None and hero!=hero_id:continue
   if difficulty is not None and (personal.mode_family(modecode)!='pve' or (contexts.get(rid) if contexts.get(rid) is not None else -2)!=difficulty):continue
   history.append((rid,row,keys))
   # Detail is read only for the visible page; no replay downloads on UI requests.
  known=[item for item in history if item[2][sort_column] is not None]
  missing=[item for item in history if item[2][sort_column] is None]
  history=sorted(known,key=lambda item:item[2][sort_column],reverse=sort_descending)+missing
  rows=[item[1] for item in history];detail=[item[0] for item in history]
  history_entries=[{'replay_id':rid,'row':row,'sort_values':keys} for rid,row,keys in history]
 if 'killers' not in shared:shared['killers']=personal.killer_statistics(db,owner,mode,map_id,hero_id,difficulty,facts=facts)
 killers=shared['killers']
 killers['filter_label']='모드: '+('전체 모드' if mode is None else modes.get(mode,'모드 '+str(mode)))+' · 맵: '+('전체 맵' if map_id is None else maps.get(map_id,'맵 '+str(map_id)))+' · 캐릭터: '+('전체 캐릭터' if hero_id is None else heroes.get(hero_id,'캐릭터 '+str(hero_id)))
 killers['filter_label']+=' · 난이도: '+('전체 난이도' if difficulty is None else difficulty_label(difficulty))
 npc_names=game_catalog.names('monsters',db)
 for item in killers['items']:
  name=(npc_names if item['kind']=='npc' else heroes).get(item['hero_id'],'이름 미확인 #'+str(item['hero_id']));item.update(hero_name=name,name=name,standing_painting_id=0)
 page_size=5 if tab!=3 and killers['items'] else 8
 total=len(rows);pages=max(1,(total+page_size-1)//page_size);page=max(0,min(page,pages-1));start=page*page_size;shown=rows[start:start+page_size]
 details=[]
 for rid in detail[start:start+page_size]:
  if checkpoint:checkpoint()
  details.append(game_detail(db,owner,rid,heroes,maps))
 if 'overview' not in shared:
  overview=card_ranking(db,owner,mode,map_id,hero_id,difficulty=difficulty,include_used=True)
  overview['basic_rows']=aggregate_metrics(aggregate);overview.update(key='overview',title='전체 카드 순위 · 현재 필터 기준')
  overview['chips']=personal.chips.aggregate(db,owner,mode,map_id,hero_id,difficulty=difficulty,facts=facts)
  overview['dice']=personal.dice.aggregate(db,owner,mode,map_id,hero_id,difficulty=difficulty,facts=facts)
  shared['overview']=overview
 overview_cards=shared['overview'].copy()
 if tab!=0:overview_cards.pop('used',None)
 return {'profile_inputs':profile_inputs(db,owner,facts=facts,rounds=rounds) if tab==0 else None,'history_all_entries':history_all_entries,'history_entries':history_entries,'profile':profile,'difficulty':difficulty if difficulty is not None else -1,'difficulty_enabled':mode is None or personal.mode_family(mode)!='pvp','difficulties':difficulty_options,'page_size':page_size,'killers':killers,'card_overview':overview_cards,'row_cards':row_cards[start:start+page_size],'schema':1,'owner_id':owner,'generated_at':int(time.time()),'hero':hero_id if hero_id is not None else -1,'heroes':hero_options,'mode':mode if mode is not None else -1,'map':map_id if map_id is not None else -1,'tab':tab,'page':page,'pages':pages,'total_rows':total,'modes':mode_options,'maps':map_options,
         'summary':[str(count)+' 경기',duration(aggregate['average_duration'])+' 평균 시간']+(['승률 미분류 '+str(stats['by_family']['other']['matches'])+' 경기'] if stats['by_family']['other']['matches'] else []),'pve_summary':personal.family_summary('PvE',stats['by_family']['pve']),'pvp_summary':personal.family_summary('PvP',stats['by_family']['pvp']),
         'columns':columns,'rows':shown,'details':details,'note':'PvE: 1위 승리/2위 패배 · PvP: 1위 승리 · 미확인 결과/모드는 승률 제외'}

UI_CACHE_VERSION=1

def history_snapshot(db,owner,mode=-1,map_id=-1,hero=-1,difficulty=-1,page=0,sort_column=0,descending=True):
 """Indexed history only: no replay parsing or cross-match insight aggregation."""
 heroes,maps,modes=references(db);difficulties=game_catalog.names('difficulties',db)
 records=db.execute('SELECT m.replay_id,m.finished_at,m.hero_id,m.map_id,m.map_type,m.rank,m.duration,m.deaths,c.difficulty FROM personal_matches m LEFT JOIN personal_match_context c ON c.replay_id=m.replay_id AND c.owner_id=m.owner_id WHERE m.owner_id=? ORDER BY m.finished_at DESC,m.replay_id DESC',(owner,)).fetchall()
 rounds=dict(db.execute('SELECT replay_id,MAX(round) FROM personal_events WHERE owner_id=? AND round>0 GROUP BY replay_id',(owner,)))
 entries=[]
 for rid,finished,h,mp,md,rank,seconds,deaths,df in records:
  family=personal.mode_family(md);outcome=personal.match_outcome(md,rank);df=df if family=='pve' else None
  date=datetime.datetime.fromtimestamp(finished,datetime.timezone(datetime.timedelta(hours=9))).strftime('%m-%d %H:%M') if finished else '-'
  row=[date,heroes.get(h,str(h)),maps.get(mp,str(mp)),modes.get(md,str(md)),('-' if family=='pvp' else difficulties.get(df,'난이도 '+str(df)) if df is not None else '미확인'),personal.result_label(md,rank),duration(seconds),str(rounds[rid])+'R' if rid in rounds else '-',number(deaths)]
  entries.append({'replay_id':rid,'row':row,'sort_values':[finished or None,row[1] if h is not None else None,row[2] if mp is not None else None,row[3] if md is not None else None,df,{'win':0,'loss':1}.get(outcome),seconds,rounds.get(rid),deaths],'mode':md,'map':mp,'hero':h,'difficulty':df,'family':family,'outcome':outcome})
 filtered=[e for e in entries if (mode==-1 or e['mode']==mode) and (map_id==-1 or e['map']==map_id) and (hero==-1 or e['hero']==hero) and (difficulty==-1 or e['family']=='pve' and (e['difficulty'] if e['difficulty'] is not None else -2)==difficulty)]
 known=[e for e in filtered if e['sort_values'][sort_column] is not None];missing=[e for e in filtered if e['sort_values'][sort_column] is None]
 filtered=sorted(known,key=lambda e:e['sort_values'][sort_column],reverse=descending)+missing
 pages=max(1,(len(filtered)+7)//8);page=min(page,pages-1);shown=filtered[page*8:page*8+8]
 def options(field,names,title):return [{'id':-1,'label':title}]+[{'id':i,'label':names.get(i,str(i)),**({'is_pvp':personal.mode_family(i)=='pvp'} if field=='mode' else {})} for i in sorted({e[field] for e in entries if e[field] is not None})]
 pve=[e for e in filtered if e['family']=='pve'];pvp=[e for e in filtered if e['family']=='pvp']
 def summary(items,title):
  wins=sum(e['outcome']=='win' for e in items);losses=sum(e['outcome']=='loss' for e in items);total=wins+losses
  return title+' '+(str(wins)+'승 '+str(losses)+'패 · '+format(wins/total*100,'.1f')+'%' if total else '기록 없음')
 return {'schema':1,'owner_id':owner,'generated_at':int(time.time()),'tab':3,'page':page,'pages':pages,'page_size':8,'total_rows':len(filtered),'mode':mode,'map':map_id,'hero':hero,'difficulty':difficulty,'difficulty_enabled':mode==-1 or personal.mode_family(mode)!='pvp',
         'modes':options('mode',modes,'전체 모드'),'maps':options('map',maps,'전체 맵'),'heroes':options('hero',heroes,'전체 캐릭터'),'difficulties':[{'id':-1,'label':'전체 난이도'}]+[{'id':i,'label':difficulties.get(i,'난이도 '+str(i))} for i in sorted({e['difficulty'] for e in entries if e['difficulty'] is not None})]+([{'id':-2,'label':'미확인'}] if any(e['family']=='pve' and e['difficulty'] is None for e in entries) else []),
         'columns':['날짜','캐릭터','맵','모드','난이도','결과','시간','종료 라운드','기절'],'rows':[e['row'] for e in shown],'details':[{'replay_id':e['replay_id']} for e in shown],'history_all_entries':entries,'history_entries':filtered,'summary':[str(len(filtered))+' 경기'],'pve_summary':summary(pve,'PvE'),'pvp_summary':summary(pvp,'PvP')}

def ui_cache_key(owner,tab=3,mode=-1,map_id=-1,hero=-1,difficulty=-1,page=0,sort_column=0,sort_descending=True):
 return '-'.join(str(v) for v in (owner,tab,mode,map_id,hero,difficulty,page,sort_column,int(sort_descending)))

def ui_cache_revision(store,owner):
 try:
  value=json.loads((store.root/'plugin-data-revision.json').read_text(encoding='utf8'))
  return value.get('revision',0) if value.get('owner_id')==owner else 0
 except (OSError,ValueError):return 0

def ui_catalog_stamp(store):
 try:
  stat=(store.root/'plugin-game-catalog.json').stat();return str(stat.st_mtime_ns//1000000)+':'+str(stat.st_size)
 except OSError:return ''

def ui_cache_fingerprint(store,owner):
 stamps=[]
 for name in ('plugin-game-catalog.json','plugin-card-names.json','plugin-land-layouts.json'):
  try:
   info=(store.root/name).stat();stamps.append((info.st_mtime_ns,info.st_size))
  except OSError:stamps.append(None)
 counts=[store.db.execute(query,(owner,)).fetchone() for query in (
  'SELECT COUNT(*),MAX(finished_at),SUM(analysis_version) FROM personal_matches WHERE owner_id=?',
  'SELECT COUNT(*),SUM(version) FROM personal_match_insights WHERE owner_id=?',
  'SELECT COUNT(*),SUM(version) FROM personal_card_stats WHERE owner_id=?')]
 return hashlib.sha256(json.dumps([UI_CACHE_VERSION,personal.VERSION,personal.cards.VERSION,personal.INSIGHTS_VERSION,owner,ui_cache_revision(store,owner),stamps,counts]).encode()).hexdigest()

def load_ui_cache(store,owner,key,fingerprint,allow_stale=False):
 path=store.root/'plugin-ui-cache'/(key+'.json')
 try:
  if path.stat().st_size>4194304:return None
  value=json.loads(path.read_text(encoding='utf8'))
  if value.get('schema')==1 and value.get('owner_id')==owner and value.get('cache_format')==UI_CACHE_VERSION and value.get('cache_key')==key and (allow_stale or value.get('cache_fingerprint')==fingerprint) and isinstance(value.get('rows'),list) and isinstance(value.get('columns'),list) and value.get('detail_only') is not True:return value
 except (OSError,ValueError,TypeError):pass
 return None

def save_ui_cache(store,value,key,fingerprint):
 value.update(cache_format=UI_CACHE_VERSION,cache_key=key,cache_fingerprint=fingerprint,
              cache_revision=ui_cache_revision(store,value['owner_id']),cache_catalog_stamp=ui_catalog_stamp(store))
 folder=store.root/'plugin-ui-cache';folder.mkdir(exist_ok=True)
 path=folder/(key+'.json');temp=path.with_suffix('.part')
 encoded=json.dumps(value,ensure_ascii=False)
 if len(encoded.encode('utf8'))>4194304:return
 temp.write_text(encoded,encoding='utf8');temp.replace(path)
 # Bounded presentation cache; database and replay retention are independent.
 for old in sorted(folder.glob('*.json'),key=lambda p:p.stat().st_mtime_ns,reverse=True)[64:]:old.unlink(missing_ok=True)

def ui_cache_status(store,owner,phase):
 path=store.root/'plugin-ui-cache-status.json';temp=path.with_suffix('.part')
 temp.write_text(json.dumps({'schema':1,'owner_id':owner,'phase':phase,'revision':ui_cache_revision(store,owner),'heartbeat':int(time.time())}),encoding='utf8');temp.replace(path)

def _match_fact(raw,owner):
 # Store IDs/counts only; names and rarity are resolved from the live catalogue.
 value=json.loads(raw);people=value.get('participants',[])
 last=max((e['round'] for p in people for e in p.get('timeline',[])
           if type(e.get('round')) is int and e['round']>0),default=0)
 person=next((p for p in people if p.get('player_id')==owner),{})
 chip=person.get('chips') or {}
 return {'last':last,'killers':value.get('killers',[]),'unknown_deaths':value.get('unknown_deaths',0),
         'deaths':value.get('deaths',0),'participants':[{'player_id':owner,'dice':person.get('dice') or {},
         'chips':{k:chip[k] for k in ('version','choices','rerolls') if k in chip}}]}

def _read_facts(path):
 try:
  checksum,payload=path.read_bytes().split(b'\n',1)
  if hashlib.sha256(payload).hexdigest().encode()==checksum:
   rows=json.loads(payload)
   if isinstance(rows,dict):return rows
 except (OSError,ValueError):pass
 return {}

def shared_statistics(store,owner,fingerprint,checkpoint=None):
 # Hash the exact stored summary, including same-version reanalysis. Avoid
 # decoding timelines again after a restart or a catalogue-only refresh.
 key=(owner,fingerprint)
 if getattr(store,'_stats_key',None)==key:return store._stats_common
 path=store.root/'plugin-ui-cache'/f'{owner}-matches-v1.cache'
 if getattr(store,'_fact_owner',None)!=owner:
  store._fact_rows=_read_facts(path);store._fact_owner=owner
 old=store._fact_rows;current={};facts={}
 rounds=dict(store.db.execute('SELECT replay_id,MAX(round) FROM personal_events WHERE owner_id=? AND round>0 GROUP BY replay_id',(owner,)))
 rows=store.db.execute('SELECT replay_id,version,CAST(summary AS BLOB) FROM personal_match_insights WHERE owner_id=?',(owner,))
 for i,(rid,version,raw) in enumerate(rows):
  if checkpoint and i%8==0:checkpoint()
  digest=hashlib.sha256(raw).hexdigest()
  entry=old.get(rid)
  if not entry or entry[0]!=digest:
   entry=old[rid]=[digest,_match_fact(raw,owner)]
  current[rid]=entry
  facts[rid]=(version,entry[1])
  if entry[1]['last']:rounds[rid]=max(rounds.get(rid,0),entry[1]['last'])
 if checkpoint:checkpoint()
 store._fact_rows=current
 try:
  path.parent.mkdir(exist_ok=True)
  payload=json.dumps(current,separators=(',',':')).encode()
  temp=path.with_suffix('.part')
  temp.write_bytes(hashlib.sha256(payload).hexdigest().encode()+b'\n'+payload)
  temp.replace(path)
 except OSError:pass
 store._stats_common={'facts':facts,'rounds':rounds}
 store._stats_key=key
 return store._stats_common

class UiRequestWaiting(Exception):pass

def warm_ui_cache(store,state,status=None,checkpoint=None):
 if not state or state.get('owner_verified') is not True:return False
 owner=state.get('owner_id')
 if type(owner) is not int or owner<=0:return False
 fingerprint=ui_cache_fingerprint(store,owner)
 failed=getattr(store,'_ui_warm_failure',None)
 if failed and failed[:2]==(owner,fingerprint) and time.monotonic()<failed[2]:return False
 for tab in (3,0,4,1,2):
  key=ui_cache_key(owner,tab)
  if load_ui_cache(store,owner,key,fingerprint) is not None:continue
  try:
   ui_cache_status(store,owner,'refreshing')
   if status:status('snapshot')
   common=shared_statistics(store,owner,fingerprint,checkpoint)
   value=make_snapshot(store.db,owner,tab=tab,common=common,checkpoint=checkpoint)
   if checkpoint:checkpoint()
   save_ui_cache(store,value,key,fingerprint)
   ui_cache_status(store,owner,'ready');return True
  except (OSError,ValueError,TypeError,sqlite3.Error,OverflowError,IndexError,KeyError):
   store._ui_warm_failure=(owner,fingerprint,time.monotonic()+30)
   ui_cache_status(store,owner,'failed');return False
 return False


def _write_ui_snapshot(root,payload):
 target=root/'plugin-ui-snapshot.json'
 temp=target.with_suffix('.part')
 temp.write_bytes(payload)
 temp.replace(target)

def publish(store,state,before_snapshot=None,defer_aggregation=False):
 if not state or type(state.get('owner_id')) is not int or state['owner_id']<=0:return False
 try:
  file=store.root/'plugin-ui-request.json'
  if file.stat().st_size>4096:return False
  request=json.loads(file.read_text(encoding='utf-8-sig'))
  if request.get('owner_id')!=state['owner_id'] or not 0<=time.time()-request.get('updated_at',0)<=60:return False
  store._ui_visible_owner=state['owner_id'] if request.get('visible') is True else None
  if request.get('visible') is False:return True
  tab=request.get('tab',0);page=request.get('page',0);mode=request.get('mode',-1);map_id=request.get('map',-1);hero_id=request.get('hero',-1);difficulty=request.get('difficulty',-1)
  if any(type(v) is not int for v in (tab,page,mode,map_id,hero_id,difficulty)) or tab not in range(5) or not 0<=page<=100000 or difficulty < -2 or difficulty>=2**31:return False
  sort_column=request.get('sort_column',0);sort_descending=request.get('sort_descending',True)
  if type(sort_column) is not int or not 0<=sort_column<9 or type(sort_descending) is not bool:return False
  detail_only=request.get('detail_only',False)
  if type(detail_only) is not bool:return False
  detail_replay=request.get('detail_replay','');detail_player=request.get('detail_player',0)
  replay_request=request.get('replay_request',False)
  if type(replay_request) is not bool:return False
  if replay_request:
   import astral_replay_view
   replay_round=request.get('replay_round',-1)
   if tab!=3 or not personal.replay.valid_id(detail_replay) or type(replay_round) is not int:return False
   where='m.owner_id=? AND m.replay_id=?';params=[state['owner_id'],detail_replay]
   for column,value in (('map_type',mode),('map_id',map_id),('hero_id',hero_id)):
    if value!=-1:where+=f' AND m.{column}=?';params.append(value)
   extra,args=personal.difficulty_clause('m',None if difficulty==-1 else difficulty)
   if not store.db.execute('SELECT 1 FROM personal_matches m WHERE '+where+extra,params+args).fetchone():return False
   result={'schema':1,'owner_id':state['owner_id'],'request_id':request.get('request_id',0),'generated_at':int(time.time()),
           'tab':tab,'page':page,'mode':mode,'map':map_id,'hero':hero_id,'difficulty':difficulty,
           'replay_view':astral_replay_view.view(store.db,state['owner_id'],detail_replay,replay_round)}
   target=store.root/'plugin-ui-snapshot.json';temp=target.with_suffix('.part');temp.write_text(json.dumps(result,ensure_ascii=False),encoding='utf8');temp.replace(target);return True
  if defer_aggregation and detail_replay:
   # Old supported insights can also be read while their refresh is queued.
   if not store.db.execute('SELECT 1 FROM personal_match_insights WHERE owner_id=? AND replay_id=? AND version>=7',(state['owner_id'],detail_replay)).fetchone():return False
   detail_only=True
  cacheable=not detail_only and not detail_replay and request.get('detail_metric',-1)<0
  key=ui_cache_key(state['owner_id'],tab,mode,map_id,hero_id,difficulty,page,sort_column,sort_descending)
  fingerprint=ui_cache_fingerprint(store,state['owner_id']) if cacheable else None
  cached=load_ui_cache(store,state['owner_id'],key,fingerprint,allow_stale=defer_aggregation) if cacheable else None
  history_only=defer_aggregation and cacheable and cached is None and tab==3
  if defer_aggregation and cached is None and not detail_only and not history_only:return False
  if cached is None and before_snapshot and not defer_aggregation:before_snapshot()
  if cached is None and cacheable and not defer_aggregation:ui_cache_status(store,state['owner_id'],'refreshing')
  if cached is not None:
   result=cached;game=None;result['generated_at']=int(time.time())
  elif detail_only:
   if tab!=3 or type(detail_replay) is not str or not personal.replay.valid_id(detail_replay) or type(detail_player) is not int:return False
   if mode!=-1 and personal.mode_family(mode)=='pvp':difficulty=-1
   where='m.owner_id=? AND m.replay_id=?';params=[state['owner_id'],detail_replay]
   for column,value in (('map_type',mode),('map_id',map_id),('hero_id',hero_id)):
    if value!=-1:where+=f' AND m.{column}=?';params.append(value)
   extra,args=personal.difficulty_clause('m',None if difficulty==-1 else difficulty)
   if not store.db.execute('SELECT 1 FROM personal_matches m WHERE '+where+extra,params+args).fetchone():return False
   records_cache=metric_records_cache(store,state['owner_id'],detail_replay,detail_player)
   shared=records_cache.setdefault((state['owner_id'],detail_replay,'shared'),{})
   if 'game' not in shared:
    shared['game']=game_detail(store.db,state['owner_id'],detail_replay,shared=shared)
   game=shared['game']
   if not any(person['player_id']==detail_player for person in game['participants']):return False
   result={'schema':1,'detail_only':True,'detail_game':game,'owner_id':state['owner_id'],
           'generated_at':int(time.time()),'tab':tab,'page':page,'mode':mode,'map':map_id,'hero':hero_id,'difficulty':difficulty}
  elif history_only:
   result=history_snapshot(store.db,state['owner_id'],mode,map_id,hero_id,difficulty,page,sort_column,sort_descending);game=None
  else:
   # A combined overview + selected match cannot itself be persisted, but it
   # can still reuse the same owner-scoped aggregation.
   common=shared_statistics(store,state['owner_id'],fingerprint or ui_cache_fingerprint(store,state['owner_id']))
   result=make_snapshot(store.db,state['owner_id'],None if mode==-1 else mode,None if map_id==-1 else map_id,tab,page,None if hero_id==-1 else hero_id,None if difficulty==-1 else difficulty,sort_column,sort_descending,common=common)
   game=next((game for game in result['details'] if game['replay_id']==detail_replay),None)
  if not detail_only and not defer_aggregation:result.update(cache_format=UI_CACHE_VERSION,cache_revision=ui_cache_revision(store,state['owner_id']),cache_catalog_stamp=ui_catalog_stamp(store))
  result['request_id']=request.get('request_id',0)
  result['supports_metric_prefetch']=True
  # Only clients that keep polling after an interim reply may opt in.
  # Continue on the worker's existing SQLite connection, sharing one request ID.
  if detail_only and request.get('summary_first') is True and request.get('detail_metric',-1)==-1:
   interim=dict(result,metrics_pending=True)
   _write_ui_snapshot(store.root,json.dumps(interim,ensure_ascii=False).encode('utf8'))
  if not detail_only:records_cache=metric_records_cache(store,state['owner_id'],detail_replay,detail_player)
  insight=None
  if game and type(detail_player) is int and any(person['player_id']==detail_player for person in game['participants']):
   shared=records_cache.setdefault((state['owner_id'],detail_replay,'shared'),{})
   if 'insight' not in shared:shared['insight']=personal.match_insights(store.db,detail_replay,state['owner_id']) or {}
   insight=shared['insight']
   result['metric_first_pages']=[value for index in range(len(METRIC_KEYS))
                                 if (value:=metric_detail(store.db,state['owner_id'],detail_replay,detail_player,index,0,insight=insight,records_cache=records_cache)) is not None]
   # Reuse the existing native page cache for every metric, not only actions.
   result['metric_action_pages']=[
    metric_detail(store.db,state['owner_id'],detail_replay,detail_player,first['metric'],page_no,insight=insight,records_cache=records_cache)
    for first in result['metric_first_pages']
    for page_no in range(1,first['pages'])]
  if request.get('detail_metric',-1)>=0:
   current=metric_detail(store.db,state['owner_id'],detail_replay,detail_player,request.get('detail_metric'),request.get('detail_page',0),insight=insight,records_cache=records_cache)
   result['metric_detail']=current
   if current and current['page']+1<current['pages']:
    result['metric_next_page']=metric_detail(store.db,state['owner_id'],detail_replay,detail_player,current['metric'],current['page']+1,insight=insight,records_cache=records_cache)
  if cacheable and not defer_aggregation:
   save_ui_cache(store,result,key,fingerprint);ui_cache_status(store,state['owner_id'],'ready')
  payload=json.dumps(result,ensure_ascii=False).encode('utf8')
  if len(payload)>4194304 and result.pop('metric_action_pages',None):
   # Respect the native reader limit; keep ordinary next-page prefetch.
   payload=json.dumps(result,ensure_ascii=False,separators=(',',':')).encode('utf8')
  _write_ui_snapshot(store.root,payload)
  return True
 except (OSError,ValueError,TypeError,sqlite3.Error,OverflowError,IndexError,KeyError):
  try:ui_cache_status(store,state['owner_id'],'failed')
  except OSError:pass
  return False
