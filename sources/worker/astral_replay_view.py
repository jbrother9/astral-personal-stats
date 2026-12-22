"""Chronological replay facts. No guessed positions, names or card ID tables."""
import json,struct,math,sqlite3
import astral_replay as replay
import astral_card_stats as cards
import astral_game_catalog as catalog
VERSION=12
REPLAY_OPS={5054,5318,1003,1113,1015,1018,5028,5022,5212,5216,5214,5056,5036,5038,5040,1007,1040,1115,1109,1096,1112,1072,1026,1117}

def movement_effects(raw):
 outer=replay.protobuf(raw);index=0
 for entry in outer.get(2,[]):
  pair=replay.protobuf(entry);node=replay.first(pair,1);value=replay.protobuf(replay.first(pair,2,b''))
  for body in value.get(1,[]):
   yield index,replay.first(outer,1),node,replay.protobuf(body)
   index+=1

def ordered_packets(data):
 """Present a predicted movement effect only after its verified arrival.

 Only the next relevant movement packet can anchor it. Never cross another
 state/action packet or guess a position for an unmatched/repeated node.
 """
 packets=[];pos=frame=0
 while pos<len(data):
  op,n=struct.unpack_from('>HI',data,pos);pos+=6;raw=data[pos:pos+n];pos+=n;frame+=1
  if op==1002:
   # Only the selection request carries the offered events.
   for body in replay.protobuf(raw).get(2,[]):
    request=replay.protobuf(body)
    if replay.first(request,1)==5317:packets.append((frame,5317,body))
  if op in REPLAY_OPS:packets.append((frame,op,raw))
 i=0
 while i<len(packets):
  frame,op,raw=packets[i]
  if op==1096 and i+1<len(packets) and packets[i+1][1]==5028:
   move_frame,_,move_raw=packets[i+1];move=replay.protobuf(move_raw);path=cards.fixed32_values(move.get(2,[]));effects=list(movement_effects(raw));nodes={e[2] for e in effects}
   if effects and all(e[1]==replay.first(move,1) for e in effects) and all(path.count(node)==1 for node in nodes):
    start=0
    for index,node in enumerate(path):
     if node not in nodes:continue
     yield move_frame,5028,move_raw,path[start:index+1],None,move_frame
     yield move_frame,1096,raw,None,node,frame
     start=index+1
    if start<len(path):yield move_frame,5028,move_raw,path[start:],None,move_frame
    i+=2;continue
  yield frame,op,raw,None,None,frame
  i+=1

def has_current(db,rid,owner):
 row=db.execute('SELECT version FROM personal_replay_views WHERE replay_id=? AND owner_id=?',(rid,owner)).fetchone()
 return bool(row and row[0]>=VERSION)

def build(data,summary,unapplied_gold=None):
 from astral_personal_data import kill_gold_rewards,terminal_unapplied_gold
 if unapplied_gold is None:unapplied_gold=terminal_unapplied_gold(data,summary)
 kill_rewards=kill_gold_rewards(data,{p['player_id'] for p in summary.get('participants',[])})
 entities={};lands={};hand={};steps=[];roundno=0;actor=0;map_data=None;seen_battles=set()
 pending={};removed=[];land_pending={};missions={}
 def mission(raw,frame,observed=False):
  f=replay.protobuf(raw);identity=replay.first(f,1)
  if not identity:return
  current={'id':identity,'state':replay.first(f,3),'targets':[{'type':replay.first(t,1),'ids':cards.fixed32_values(t.get(2,[])),'value':signed(replay.first(t,3))} for b in f.get(2,[]) if (t:=replay.protobuf(b))]}
  previous=missions.get(identity)
  if previous==current:return
  missions[identity]=current
  emit(frame,'mission',mission=current,previous=previous,observed=observed)
 property_fields={'CureCount':(64,15),'SalaryCount':(65,16),'MarkCount':(66,17),'CounterCount':(73,21),'ModifyNum':(74,22),'UniqueNum':(88,28),'EnergyNum':(90,31),'CrimeNum':(92,32)}
 def buff(raw,previous=None):
  f=replay.protobuf(raw)
  if isinstance(replay.first(f,2),bytes):f=replay.protobuf(replay.first(f,2,b''))
  uid=replay.first(f,1);old=(previous or {}).get(uid,{})
  definition=replay.first(f,2) or old.get('definition_id',0)
  source=replay.protobuf(replay.first(f,50,b'')) if 50 in f else None
  if type(uid) is int and uid>0 and type(definition) is int and definition>0:return {'instance_id':uid,'definition_id':definition,'progress':signed(replay.first(f,11)),'source_type':replay.first(source,1) if source is not None else old.get('source_type',0),'source_id':replay.first(source,2) if source is not None else old.get('source_id',0)}
 def sync_hand(pid,values):
  current=[]
  for rawc in values:
   c=replay.protobuf(rawc);uid=replay.first(c,1);definition=replay.first(c,2)
   if uid and definition:hand[(pid,uid)]=definition;current.append({'instance_id':uid,'definition_id':definition})
  update(pid,cards=current,cards_known=True)
 def effects(e):
  pid=replay.first(e,1)
  if pid not in entities:return
  for field,key in ((4,'attack'),(5,'defense')):
   if field in e:update(pid,**{key:signed(replay.first(replay.protobuf(replay.first(e,field,b'')),5))})
  if 6 in e:
   change=replay.protobuf(replay.first(e,6,b''));target=replay.first(change,1) or pid;operation=replay.first(change,3)
   current={b['instance_id']:b for b in entities.get(target,{}).get('buffs',[])}
   if operation==0:current={b['instance_id']:b for rawb in change.get(4,[]) if (b:=buff(rawb))}
   elif operation in (1,2,3) and 2 in change:
    b=buff(replay.first(change,2,b''),current)
    if b:
     if operation==2:current.pop(b['instance_id'],None)
     else:current[b['instance_id']]=b
   update(target,buffs=list(current.values()))
  if 27 in e:
   change=replay.protobuf(replay.first(e,27,b''));target=replay.first(change,1) or pid
   increase=signed(replay.first(change,2));decrease=signed(replay.first(change,3))
   update(target,movement=increase-decrease)
  properties=dict(entities[pid].get('properties',{}))
  for key,(_,field) in property_fields.items():
   if field in e:properties[key]=signed(replay.first(replay.protobuf(replay.first(e,field,b'')),4))
  update(pid,properties=properties)
 def person(raw,kind):
  p=replay.protobuf(raw);pid=replay.first(p,1)
  if not pid or 10 not in p:return
  h=replay.protobuf(replay.first(p,10,b''));hid=replay.first(h,2)
  old=entities.get(pid,{})
  value={'player_id':pid,'hero_id':hid or old.get('hero_id',0),'standing_painting_id':replay.first(h,46) or old.get('standing_painting_id',0),
   'name':replay.text(replay.first(p,2,b'')) or old.get('name',''),'node':replay.first(h,3),'hp':signed(replay.first(h,14)),
   'hp_max':signed(replay.first(h,23)),'gold':signed(replay.first(h,7)),'attack':signed(replay.first(h,16)),'defense':signed(replay.first(h,15)),'movement':signed(replay.first(h,20))-signed(replay.first(h,21)),'star':replay.first(h,33),'kind':kind,'alive':signed(replay.first(h,14))>0,
   'buffs':[b for rawb in h.get(4,[]) if (b:=buff(rawb))],'properties':{key:signed(replay.first(h,field)) for key,(field,_) in property_fields.items()},
   'chips':[{'definition_id':replay.first(c,1),'count':replay.first(c,2)} for rawc in h.get(52,[]) if (c:=replay.protobuf(rawc))]}
  entities[pid]=value;pending[pid]=value.copy()
  sync_hand(pid,h.get(8,[]))
 def remember(pid,raw):
  c=replay.protobuf(raw);uid=replay.first(c,1);definition=replay.first(c,2)
  if uid and definition:hand[(pid,uid)]=definition
 def update(pid,**values):
  if pid not in entities:return
  entities[pid]={**entities[pid],**values};pending[pid]=entities[pid].copy()
 def emit(frame,kind,subject=0,**detail):
  steps.append({'frame':frame,'round':roundno,'map_data_id':map_data,'actor':actor,'kind':kind,'subject':subject,'detail':detail,
   'phase':'round' if actor==0 and roundno>0 else 'npc' if entities.get(actor,{}).get('kind')=='npc' else 'player' if actor>0 else 'setup','entities':list(pending.values()),'removed':removed.copy(),'lands':[{'node_id':n,'land_type':k} for n,k in land_pending.items()]})
  pending.clear();removed.clear();land_pending.clear()
 offer=trigger=None;init_npc=None;reward_hands={};reward_frame=-1
 for frame,op,raw,move_path,effect_node,source_frame in ordered_packets(data):
  f=replay.protobuf(raw)
  previous_init=init_npc;init_npc=None
  if op==5317:
   offer=(roundno,replay.first(f,2),cards.fixed32_values(replay.protobuf(replay.first(f,3,b'')).get(2,[])))
   continue
  if op==5318:
   pid,eid=replay.first(f,1),replay.first(f,2)
   if trigger and trigger['frame']+1==frame and trigger['subject']==pid and trigger['detail']['event_id']==eid:
    trigger['detail']['selected']=True
    if offer and offer[:2]==(roundno,pid) and eid in offer[2]:trigger['detail']['candidates']=offer[2]
   offer=trigger=None
   continue
  if op!=5054:offer=None
  if op==5054:
   from astral_personal_data import fixed64_target_ids
   emit(frame,'event',replay.first(f,1),event_id=replay.first(f,2),target_ids=fixed64_target_ids(f.get(3,[])))
   trigger=steps[-1]
  elif op in (1003,1113):
   room=replay.protobuf(replay.first(f,1 if op==1003 else 2,b''));roundno=replay.first(room,14,roundno);new_map_data=replay.first(room,15,map_data)
   if map_data!=new_map_data:lands.clear()
   map_data=new_map_data
   if op==1113:actor=replay.first(f,1)
   active=set()
   for field,kind in ((9,'player'),(10,'npc')):
    for rawp in room.get(field,[]):
     p=replay.protobuf(rawp);active.add(replay.first(p,1));person(rawp,kind)
   for pid in list(entities):
    if pid not in active:entities.pop(pid);pending.pop(pid,None);removed.append(pid)
   for value in room.get(12,[]):
    pair=replay.protobuf(value);land=replay.protobuf(replay.first(pair,2,b''));node=replay.first(pair,1);kind=replay.first(land,2)
    if lands.get(node)!=kind:lands[node]=kind;land_pending[node]=kind
   # Newer replays keep converted platforms separately from the base Lands.
   # Observed Room field 90 is node -> current land type; effect 33 below
   # supplies the exact change time and is checked against these snapshots.
   for value in room.get(90,[]):
    pair=replay.protobuf(value);node=replay.first(pair,1);kind=replay.first(pair,2)
    if node in lands and lands[node]!=kind:lands[node]=kind;land_pending[node]=kind
   emit(frame,'turn' if actor else 'start',actor)
   for body in room.get(50,[]):mission(body,frame,observed=True)
  elif op in (1015,1117):
   current=replay.first(f,1,roundno)
   if current!=roundno:actor=0
   roundno=current
  elif op==1026:actor=replay.first(f,1)
  elif op==1072:
   for body in f.get(1,[]):mission(body,frame)
  elif op==1018:
   for rawp in f.get(1,[]):person(rawp,'npc')
   emit(frame,'spawn',initialized=bool(previous_init and previous_init[0]==frame-1 and previous_init[1] in pending))
  elif op==1109:
   pid=replay.first(f,2);sync_hand(pid,f.get(1,[]));emit(frame,'hand',pid)
   if frame==reward_frame+1 and pid in reward_hands:
    steps[-1]['detail']['mission_reward']=reward_hands.pop(pid)
    reward_frame=frame
  elif op==1112:
   pid=replay.first(f,1)
   update(pid,chips=[{'definition_id':replay.first(c,1),'count':replay.first(c,2)} for rawc in f.get(52,[]) if (c:=replay.protobuf(rawc))]);emit(frame,'status',pid)
  elif op==5028:
   pid=replay.first(f,1);path=move_path if move_path is not None else cards.fixed32_values(f.get(2,[]));before=entities.get(pid,{}).get('node')
   if path:
    update(pid,node=path[-1]);emit(frame,'move',pid,path=([before] if before is not None else [])+path,distance=len(path))
  elif op==5214:
   pid=replay.first(f,1);node=replay.first(f,2)
   if node in lands:update(pid,node=node);emit(frame,'position',pid)
  elif op==5056:
   pid=replay.first(f,1)
   from astral_personal_data import fixed64_target_ids
   targets=fixed64_target_ids(f.get(3,[]))
   if replay.first(f,8):emit(frame,'skill',pid,skill_id=replay.first(f,9),target_ids=targets)
   elif replay.first(f,2):update(pid,cards_known=False);emit(frame,'card',pid,card_id=replay.first(f,2),target_ids=targets)
  elif op==5022:
   pid=replay.first(f,3);emit(frame,'dice',pid,values=cards.fixed32_values(f.get(1,[])),point=replay.first(f,2))
  elif op in (5038,5040):emit(frame,'battle_dice',replay.first(f,1),face=replay.first(f,2),role='공격' if op==5038 else '회피' if replay.first(f,3) else '방어')
  elif op==5212 and replay.first(f,2):
   pid=replay.first(f,1);definition=replay.first(f,2);current={c['definition_id']:c['count'] for c in entities.get(pid,{}).get('chips',[])}
   if not replay.first(f,3):current[definition]=current.get(definition,0)+1
   update(pid,chips=[{'definition_id':k,'count':v} for k,v in current.items()]);emit(frame,'chip',pid,chip_id=definition,reroll=bool(replay.first(f,3)))
  elif op==5216:emit(frame,'shop',replay.first(f,1))
  elif op==5036 and replay.first(f,2) and not replay.first(f,3):
   pid=replay.first(f,1);update(pid,cards_known=False);emit(frame,'battle_card',pid,card_id=hand.get((pid,replay.first(f,2)),0))
  elif op==1007:
   battle=replay.protobuf(replay.first(f,1,b''));bid=replay.first(battle,1)
   if bid not in seen_battles:
    seen_battles.add(bid);a=replay.first(replay.protobuf(replay.first(battle,2,b'')),1);d=replay.first(replay.protobuf(replay.first(battle,3,b'')),1)
    emit(frame,'battle',a,attacker=a,defender=d,battle_id=bid,counter=bool(replay.first(battle,8)))
  elif op==1040:
   if replay.first(f,1) and replay.first(f,1) not in entities:init_npc=(frame,replay.first(f,1))
   cause=replay.protobuf(replay.first(f,2,b''));changes=[];land_changes=[];star_before={pid:e.copy() for pid,e in entities.items()};star_ids=[]
   if not replay.first(f,1) and replay.first(cause,1)==18 and replay.first(cause,3):
    reward_hands={};reward_frame=frame
   for rawe in f.get(4,[]):
    e=replay.protobuf(rawe);pid=replay.first(e,1)
    if unapplied_gold and 2 in e:
     gold=replay.protobuf(replay.first(e,2,b''))
     if (source_frame,pid,signed(replay.first(gold,3)),signed(replay.first(gold,4))) in unapplied_gold:
      e.pop(2)
      if not set(e)-{1}:continue
    if reward_frame==frame and pid and 9 in e and replay.first(replay.protobuf(replay.first(e,9)),1)==pid:
     reward_hands[pid]=replay.first(cause,3)
    effects(e)
    if 11 in e and pid in entities:
     level=replay.protobuf(replay.first(e,11,b''));current=replay.first(level,2)
     if current>entities[pid].get('star',0):star_ids.append(pid)
     update(pid,star=current)
    for raw_land in e.get(33,[]):
     change=replay.protobuf(raw_land);node=replay.first(change,1);before=replay.first(change,2);after=replay.first(change,3)
     if node in lands and type(after) is int and after>0:
      lands[node]=after;land_pending[node]=after;land_changes.append({'node_id':node,'before':before,'after':after})
    if pid not in entities:continue
    for field,key in ((2,'gold'),(3,'hp')):
     if field in e:
      value=replay.protobuf(replay.first(e,field,b''));before=signed(replay.first(value,3));after=signed(replay.first(value,4));values={key:after}
      if key=='hp':
       values['alive']=after>0
       if 7 in value:values['hp_max']=signed(replay.first(value,7))
      update(pid,**values)
      if before!=after:changes.append({'player_id':pid,'stat':key,'before':before,'after':after})
    if 7 in e:
     place=replay.protobuf(replay.first(e,7,b''));node=replay.first(place,1)
     if node in lands:update(pid,node=node)
   star_changes=[]
   for pid,old in star_before.items():
    new=entities.get(pid,{})
    for key in ('attack','defense','hp_max','movement'):
     if key in old and key in new and old[key]!=new[key]:changes.append({'player_id':pid,'stat':key,'before':old[key],'after':new[key]})
   for pid in dict.fromkeys(star_ids):
    old=star_before[pid];new=entities[pid];stats=[]
    for key in ('gold','hp','hp_max','attack','defense','movement'):
     if key in old and key in new and old[key]!=new[key]:stats.append({'player_id':pid,'stat':key,'before':old[key],'after':new[key]})
    star_changes.append({'player_id':pid,'before':old.get('star',0),'after':new['star'],'stats':stats})
   sync_targets=[replay.first(e,1) for b in f.get(4,[]) if (e:=replay.protobuf(b)) and 6 in e and replay.first(replay.protobuf(replay.first(e,6,b'')),3)==0]
   if changes or pending or land_changes:emit(frame,'star' if star_changes else 'land_change' if land_changes else 'change',replay.first(f,1),changes=changes,star_changes=star_changes,land_changes=land_changes,cause_type=replay.first(cause,1),cause_id=replay.first(cause,3),kill_reward=kill_rewards.get(source_frame),buff_sync_targets=sync_targets)
  elif op==1096:
   for index,pid,node,attr in movement_effects(raw):
    if effect_node is not None and node!=effect_node:continue
    changes=[];attribute_before={target:e.copy() for target,e in entities.items()}
    for rawe in attr.get(4,[]):
     e=replay.protobuf(rawe);target=replay.first(e,1)
     effects(e)
     for field,key in ((2,'gold'),(3,'hp')):
      if field not in e:continue
      value=replay.protobuf(replay.first(e,field,b''));before=signed(replay.first(value,3));after=signed(replay.first(value,4));update(target,**{key:after,**({'alive':after>0} if key=='hp' else {})})
      if before!=after:changes.append({'player_id':target,'stat':key,'before':before,'after':after})
    for target,old in attribute_before.items():
     new=entities.get(target,{})
     for key in ('attack','defense','hp_max','movement'):
      if key in old and key in new and old[key]!=new[key]:changes.append({'player_id':target,'stat':key,'before':old[key],'after':new[key]})
    cause=replay.protobuf(replay.first(attr,2,b''))
    if changes or pending:emit(frame,'change',pid,changes=changes,cause_type=replay.first(cause,1),cause_id=replay.first(cause,3),movement_node=node,source_frame=source_frame)
  elif op==1115:
   pid=replay.first(f,1);update(pid,hp=0,alive=False);emit(frame,'death',pid,killer=replay.first(f,3))
 # Unflushed state must never leak into an earlier event.
 annotate_recalculations(steps)
 return {'version':VERSION,'map_id':summary['map_id'],'map_data_id':map_data,'steps':steps}

def annotate_recalculations(steps):
 """Bind a stat-recalculation/snapshot envelope, without inventing a cause ID."""
 state={}
 for i,step in enumerate(steps):
  previous=state.copy()
  for e in step['entities']:state[e['player_id']]=e
  detail=step['detail'];stats=detail.get('changes',[])
  if step['kind']!='change' or detail.get('cause_type') or detail.get('cause_id') or not any(c['stat']=='movement' for c in stats):continue
  targets={c['player_id'] for c in stats}
  if len(targets)!=1 or any(c['stat'] not in ('attack','defense','hp_max','movement') for c in stats):continue
  pid=next(iter(targets));old={b['instance_id']:b for b in previous.get(pid,{}).get('buffs',[])}
  for following in steps[i+1:i+4]:
   fd=following['detail']
   if following['kind']!='change' or following['round']!=step['round'] or following['frame']-step['frame']>3:break
   if pid not in fd.get('buff_sync_targets',[]):continue
   person=next((e for e in following['entities'] if e['player_id']==pid),None)
   if person is None:break
   remaining={b['instance_id'] for b in person.get('buffs',[])};removed=[b for uid,b in old.items() if uid not in remaining]
   if removed and all(b.get('source_type') in (1,2,6) and b.get('source_id') for b in removed):
    detail['recalculated_buffs']=removed;fd['recalculation_anchor']=step['frame'];members=[step['frame'],following['frame']];removed_ids={b['instance_id'] for b in removed}
    for intermediate in steps[i+1:i+4]:
     if intermediate is following:break
     md=intermediate['detail'];values=md.get('changes',[])
     if md.get('cause_type')==7 and md.get('cause_id',0) in removed_ids|{0} and values and all(c['player_id']==pid and c['stat'] in ('attack','defense','hp_max','movement') for c in values):members.append(intermediate['frame'])
    detail['recalculation_members']=members
   break

def signed(v):return v-2**32 if v>=2**31 else v

def action_context(steps,participants,player):
 """Index only the immediate sequence after a use, before the next action."""
 from collections import defaultdict
 hp=defaultdict(list);sources=defaultdict(list);contexts={};battles=defaultdict(list)
 for p in participants:
  if p['player_id']==player:
   for encounter in p.get('battles') or []:
    phases=encounter.get('phases') or []
    if not phases:continue
    first=phases[0];bid=first.get('battle_id')
    if not bid or first.get('counter') or first['attacker']['player_id']!=player:continue
    battles[encounter['round'],bid,first['defender']['player_id']].append(phases)
  for event in p.get('timeline',[]):
   d=event['detail']
   if event['kind']=='HP 변화' and d.get('cause_type') in (1,2):
    hp[event['round'],d['cause_type'],d.get('cause_id'),p['player_id']].append(d)
 for i,s in enumerate(steps):
  d=s['detail']
  if s['kind']=='change' and d.get('cause_type') in (1,2):
   for pid in {e['player_id'] for e in s['entities']}:
    sources[s['round'],d['cause_type'],d.get('cause_id'),pid].append(i)
 for i,s in enumerate(steps):
  d=s['detail']
  if s['kind'] not in ('card','skill') or s['subject']!=player:continue
  skill=s['kind']=='skill';identity=d.get('skill_id' if skill else 'card_id')
  info=contexts[s['frame']]={'hp':{},'deaths':set(),'notes':[],'draws':set()}
  if not identity:continue
  # Match by the caster and source, including delayed HP after a knockout
  # or an intervening chip grant. Never cross an unrelated action.
  for j in range(i+1,min(i+25,len(steps))):
   z=steps[j];detail=z['detail'];kind=z['kind'];actor=z['subject']
   gap=z['frame']-s['frame']
   if z['round']!=s['round'] or gap>24:break
   if kind=='change':
    if actor!=player or detail.get('cause_type')!=(1 if skill else 2) or detail.get('cause_id')!=identity:continue
    for e in z['entities']:
     pid=e['player_id'];key=(s['round'],detail['cause_type'],identity,pid)
     values=hp.get(key,[]);indices=sources.get(key,[])
     if values and len(values)==len(indices):
      h=values[indices.index(j)]
      if h.get('before')==h.get('after')==e.get('hp') and h.get('requested_change'):
       info['hp'].setdefault(pid,h)
    for change in detail.get('changes',[]):
     if change['stat']=='hp':info['hp'][change['player_id']]=change
   elif kind=='death':
    if actor==player and not detail.get('killer'):info['deaths'].add(actor)
    elif actor!=player:break
   elif kind=='chip' and actor==player:continue
   elif kind in ('hand','status','mission'):continue
   else:break
  # Repeated source-less deal/sync pairs after a skill are context only.
  # Require an immediate deal to another player and stop at other actions.
  if skill and i+1<len(steps) and steps[i+1]['frame']==s['frame']+1 and steps[i+1]['subject']!=player:
   for j in range(i+1,min(i+25,len(steps)-1)):
    z=steps[j];detail=z['detail'];sync=steps[j+1]
    if z['round']!=s['round'] or z['kind'] not in ('change','hand') or detail.get('changes'):break
    if z['kind']=='hand' or detail.get('cause_type') in (7,17):continue
    if detail.get('cause_type') or detail.get('cause_id') or sync['kind']!='hand' or sync['subject']!=z['subject'] or sync['frame']!=z['frame']+1:break
    info['draws'].add(sync['frame'])
  # Follow-ups are observations, not damage or rewards attributed to a skill.
  for z in steps[i+1:i+10]:
   if z['round']!=s['round'] or z['frame']-s['frame']>14:break
   actor=z['subject'];kind=z['kind'];detail=z['detail']
   if kind in ('change','hand','status') and actor in (0,player):continue
   if actor!=player:break
   if skill and kind=='shop':info['notes'].append((player,'shop',None))
   if skill and kind=='event':info['notes'].append((player,'event',detail))
   if kind=='battle' and not detail.get('counter') and detail.get('attacker')==player:
    opponent=detail.get('defender')
    if opponent in d.get('target_ids',[]) or (skill and not d.get('target_ids') and z['frame']-s['frame']<=5):
     # Join only the exact opening battle and its recorded counter, never
     # another fight with the same opponent during this turn.
     matches=battles.get((s['round'],detail.get('battle_id'),opponent),[])
     outcome=None
     if len(matches)==1:
      phases=matches[0]
      if phases[0].get('defeated'):outcome='처치'
      elif any(p.get('counter') and p.get('defeated') and p['attacker']['player_id']==opponent and p['defender']['player_id']==player for p in phases[1:]):outcome='처치당함'
     info['notes'].append((opponent,'battle',outcome))
   break
 return contexts

def add_hand_result(target,title,cards,removed=False):
 if not cards:return
 names=', '.join(c['name']+(' ×'+str(c['count']) if c['count']>1 else '') for c in cards)
 note=title+' · '+names
 target.setdefault('hand_results',[]).append({'title':title,'removed':removed,'cards':cards,'note':note,'names':names})
 target['notes'].append(note)

def event_choice_text(detail,event_name):
 eid=detail['event_id'];name=event_name(eid)
 text='이벤트 발동'+(' · '+name if name else '')
 others=[event_name(k) or '이름 미확인' for k in detail.get('candidates',[]) if k!=eid]
 return text+('\n미선택 · '+' / '.join(others) if others else '')

def enrich_action(targets,people,info,event_name,window):
 def target(pid):
  item=next((t for t in targets if t['player_id']==pid),None)
  if item is None:
   item={k:people[pid][k] for k in ('player_id','label','hero_id','standing_painting_id')}
   item.update(notes=[],damage=0,healing=0,defeated=False,buff_changes=[])
   targets.append(item)
  return item
 for pid,h in info['hp'].items():
  if pid not in people:continue
  t=target(pid)
  if 'hp_before' in t:continue
  before,after=h['before'],h['after']
  t.update(hp_before=before,hp_after=after,damage=max(0,before-after),healing=max(0,after-before))
  if before==after:t['notes'].append('회복 0' if h['requested_change']>0 else '피해 0')
  if pid in info['deaths'] and before>0 and after<=0:t.update(defeated=True,result_label='기절')
 draws={}
 for event in window:
  if event['frame'] not in info['draws'] or event['kind']!='hand':continue
  for change in event.get('hand_changes',[]):
   pid=change['player_id']
   if pid!=event['subject'] or pid not in people or change['removed']:continue
   for card in change['added']:
    draws.setdefault(pid,[]).append(card)
 for pid,cards in draws.items():
  add_hand_result(target(pid),'직후 손패 추가',cards)
 for pid,kind,identity in info['notes']:
  if pid not in people:continue
  note='직후 상점 방문' if kind=='shop' else '직후 전투' if kind=='battle' else '직후 이벤트'
  if kind=='battle' and identity:
   target(pid)['result_label']=identity
   if identity=='처치당함':note+=' · 상대 반격'
  if kind=='event' and identity:
   eid=identity.get('event_id')
   name=event_name(eid,3) if eid else ''
   if name:note+=' · '+name
   candidates=identity.get('candidates') or []
   if identity.get('selected') and eid in candidates and any(k!=eid for k in candidates):
    target(pid)['event_choice']=event_choice_text(identity,event_name)
  target(pid)['notes'].append(note)

def knockout_hits(steps,participants,player,named):
 # Match the ordered death packets, keeping separate instances of the same NPC.
 from collections import defaultdict
 people={p['player_id']:p for p in participants}
 pending={};groups=defaultdict(list);expected=defaultdict(list)
 movement={};packets={};defeats=defaultdict(set);cards={};late={}
 battles={(b['round'],phase.get('battle_id'),phase['attacker']['player_id'],phase['defender']['player_id'],h['before'],h['after'])
          for b in people.get(player,{}).get('battles') or [] for phase in b.get('phases',[]) for h in phase.get('hits',[])}
 for i,s in enumerate(steps):
  d=s['detail'];victim=s['subject']
  if s['kind']=='turn':
   pending.clear();movement.clear();cards.clear();late.clear()
  if s['kind']=='skill':
   movement[s['round'],victim,d.get('skill_id')]=[]
  if s['kind']=='card':
   cards[victim]=d.get('card_id');late.pop(victim,None)
  if s['kind']=='change':
   if d.get('cause_type')==1:
    # A single movement skill can deal damage on several separate tiles.
    batch=movement.get((s['round'],victim,d.get('cause_id'))) if 'movement_node' in d else None
    if batch is None:batch=[]
    batch.append(i);packets[i]=batch
   for c in d.get('changes',[]):
    if c['stat']!='hp':continue
    target=c['player_id'];delayed=late.pop(target,None)
    if delayed and target==victim and d.get('cause_type')==2 and d.get('cause_id')==delayed[1] and c['before']>0>=c['after']:
     # The timeline's independently resolved hp_frame must agree below.
     delayed[0].update(actor=target,source=0,target=target,hp_before=c['before'],hp_after=c['after'],
                       cause_type=2,cause_id=delayed[1],late_frame=s['frame'],packet=i)
     packets[i]=[i];defeats[i].add(target)
     continue
    pending[target]=(i,c)
  if s['kind']!='death':continue
  hit=pending.pop(victim,None);killer=d.get('killer') or 0
  if victim==player:kind='사망'
  elif killer==player and victim not in people:kind='NPC 마지막 공격'
  else:continue
  entity=next((e for e in s['entities'] if e['player_id']==victim),{})
  group=(s['round'],kind,killer if victim==player else entity.get('hero_id'))
  groups[group].append({})
  if not killer and victim==player and cards.get(victim) and not hit:
   late[victim]=(groups[group][-1],cards[victim])
  if not hit:continue
  packet,c=hit;step=steps[packet];cause=step['detail']
  # Multi-kill notifications can follow several intervening rewards/missions.
  # Only extend the window for the same killer and the last HP packet.
  if step['round']!=s['round'] or not c['before']>0>=c['after']:continue
  if s['frame']-step['frame']>5 and (not killer or step['subject']!=killer):
   # Battle HP messages use the defender as subject. Confirm the exact phase.
   if cause.get('cause_type')!=12 or (s['round'],cause.get('cause_id'),killer,victim,c['before'],c['after']) not in battles:continue
  changes=[x for x in cause['changes'] if x['stat']=='hp' and x['player_id']==victim]
  groups[group][-1]={'source':killer,'target':victim,'actor':step['subject'],'action_before':changes[0]['before'],'hp_before':c['before'],'hp_after':c['after'],
   'cause_type':cause.get('cause_type'),'cause_id':cause.get('cause_id'),'hp_max_before':entity.get('hp_max'),'hp_max_after':entity.get('hp_max')}
  if packet in packets and step['subject']==killer:
   groups[group][-1]['packet']=packet;defeats[packet].add(victim)
 for position,e in enumerate(people.get(player,{}).get('timeline',[])):
  if e['kind'] not in ('사망','NPC 마지막 공격'):continue
  d=e['detail'];identity=d.get('killer_id',0) if e['kind']=='사망' else d.get('target_hero_id')
  expected[e['round'],e['kind'],identity].append((position,e))
 result={};effects={}
 for group,events in expected.items():
  hits=groups[group]
  if len(hits)!=len(events):continue
  for (position,event),hit in zip(events,hits):
   if hit and all(event['detail'].get(k,hit[k])==hit[k] for k in ('hp_before','hp_after')):
    if 'late_frame' in hit and any(hit[k]!=event['detail'].get(field) for k,field in
      [('late_frame','hp_frame'),('cause_type','cause_type'),('cause_id','cause_id'),('target','victim_id')]):continue
    if 'packet' in hit:
     batch=packets[hit.pop('packet')]
     if batch[0] not in effects:effects[batch[0]]=knockout_effect(steps,batch,defeats,named)
     hit['effect_targets']=effects[batch[0]]
    result[position]=hit
 return result

def knockout_effect(steps,batch,defeats,named):
 # Use only the attributed changes. Snapshot diffs would include unrelated
 # buffs, shop transactions and other events between movement tiles.
 entities={};events=[];rewards={}
 for i in batch:
  s=steps[i];d=s['detail']
  entities.update((e['player_id'],e) for e in s['entities'])
  changes=d['changes']
  if 'movement_node' in d:
   coins=sum(c['after']-c['before'] for c in changes if c['stat']=='gold' and c['player_id']==s['subject'])
   if coins>0 and len(defeats[i])==1:rewards[next(iter(defeats[i]))]=coins
   changes=[c for c in changes if c['stat']=='hp']
  events.append({'kind':'change','stat_changes':changes})
  events.extend({'kind':'death','subject':pid} for pid in defeats[i])
 first={'subject':steps[batch[0]]['subject'],'entities':[named(e) for e in entities.values()]}
 targets=card_effect(first,first,[first,*events],has_unlinked=True)['targets']
 for t in targets:
  if t['player_id'] in rewards:t['notes'].append('처치 보상 +'+str(rewards[t['player_id']])+'코인')
 return [t for t in targets if t['player_id'] in entities]

def damage_packets(steps,participant,named):
 """Index individual HP deltas without losing the other hits in the packet."""
 from collections import defaultdict
 player=participant['player_id'];expected=defaultdict(list);observed=defaultdict(list)
 for pos,e in enumerate(participant.get('timeline',[])):
  d=e['detail'];cause=d.get('cause_type')
  if cause not in (1,2) or d.get('not_applied'):continue
  if e['kind']=='가한 피해':
   actor=player;target=d.get('target');before=d.get('hp_before');after=d.get('hp_after')
  elif e['kind']=='HP 변화':
   actor=d.get('source') or (player if cause==2 else None)
   target=player;before=d.get('before');after=d.get('after')
  else:continue
  if actor and target and before is not None and after is not None and before>after:
   expected[e['round'],actor,cause,d.get('cause_id'),target,before,after].append(pos)
 if not expected:return {}
 pending={};defeats=defaultdict(set)
 for i,s in enumerate(steps):
  d=s['detail'];actor=s['subject']
  if s['kind']=='turn':pending.clear()
  if s['kind']=='death':
   idx=pending.pop(actor,None)
   if idx is not None and steps[idx]['subject']==d.get('killer'):defeats[idx].add(actor)
  if s['kind']!='change':continue
  for c in d.get('changes',[]):
   if c['stat']!='hp':continue
   target=c['player_id'];pending.pop(target,None)
   if d.get('cause_type') not in (1,2) or c['before']<=c['after']:continue
   if c['after']<=0:pending[target]=i
   key=(s['round'],actor,d['cause_type'],d.get('cause_id'),target,c['before'],c['after'])
   if key in expected:observed[key].append(i)
 results={};cache={}
 for key,positions in expected.items():
  if len(positions)!=len(observed[key]):continue
  for pos,i in zip(positions,observed[key]):
   if i not in cache:
    cache[i]=knockout_effect(steps,[i],defeats,named)
   results[pos]=cache[i]
 return results

def view(db,owner,rid,roundno=None,*,action_player=None,action_insight=None):
 row=db.execute('SELECT summary FROM personal_replay_views WHERE replay_id=? AND owner_id=?',(rid,owner)).fetchone()
 value=json.loads(row[0]) if row else {}
 if value.get('version') not in (3,4,5,6,7,8,9,10,11,VERSION):
  preparation='updating' if row else 'preparing';note=''
  try:
   job=db.execute('SELECT status FROM plugin_requests WHERE replay_id=? AND owner_id=?',(rid,owner)).fetchone()
   if job and job[0]=='failed':preparation='failed';note='리플레이 원본을 받지 못했습니다. 수집 실패 목록에서 다시 시도할 수 있습니다.'
   elif job and job[0]=='excluded':preparation='excluded';note='수집에서 제외된 경기입니다.'
  except sqlite3.Error:pass
  return {'replay_id':rid,'ready':False,'preparation':preparation,'note':note}
 steps=value['steps'];rounds=sorted({s['round'] for s in steps if s['round']>0});roundno=roundno if roundno in rounds else (rounds[0] if rounds else 0)
 heroes=catalog.hero_names(db);monsters=catalog.names('monsters',db);card_names=catalog.names('cards',db);skills=catalog.names('skills',db);chips=catalog.names('chips',db);land_names=catalog.names('lands',db);buff_catalog=(catalog.load(db) or {}).get('buffs',{})
 event_name=catalog.event_resolver(db)
 events=catalog.metadata('events',db);map_events=catalog.metadata('map_events',db)
 chip_catalog=catalog.metadata('chips',db);building_names=catalog.names('buildings',db)
 entities={};lands={};frames=[];active_map=None
 def named(e):
  hero=e['hero_id'];name=(heroes if e['kind']=='player' else monsters).get(hero,'이름 미확인 #'+str(hero))
  buffs=[]
  for b in e.get('buffs',[]):
   entry=buff_catalog.get(b['definition_id'],{})
   if entry.get('visible') is False or (b.get('progress',0)==0 and entry.get('show_zero') is False):continue
   buffs.append({**b,'name':entry.get('name') or '버프 #'+str(b['definition_id']),'show_count':b.get('progress',0)>0})
  for key,count in e.get('properties',{}).items():
   if count<=0:continue
   entries=[v for v in buff_catalog.values() if v.get('property_key')==key];entry=entries[0] if len(entries)==1 else {}
   buffs.append({'definition_id':entry.get('id',0),'property_key':key,'name':entry.get('name') or '상태 · '+key,'progress':count,'show_count':True})
  return {**{k:v for k,v in e.items() if k!='properties'},'buffs':buffs,'chips':[{**c,'rarity':chip_catalog.get(c['definition_id'],{}).get('rarity',0),'name':chips.get(c['definition_id'],'칩 #'+str(c['definition_id']))} for c in e.get('chips',[])],'cards':[{**c,'name':card_names.get(c['definition_id'],'카드 #'+str(c['definition_id']))} for c in e.get('cards',[])],'label':(e.get('name')+' · ' if e.get('name') else '')+name}
 def label(pid):return named(entities[pid])['label'] if pid in entities else '대상 #'+str(pid)
 def origin_title(detail):
  kind=detail.get('cause_type');identity=detail.get('cause_id',0)
  if kind==1 and skills.get(identity):return '스킬 효과 · '+skills[identity]
  if kind==2 and card_names.get(identity):return '카드 효과 · '+card_names[identity]
  if kind==17 and chips.get(identity):return '칩 효과 · '+chips[identity]
  if kind==24 and building_names.get(identity):return '건물 효과 · '+building_names[identity]
  if kind==7 and detail.get('origin_buff'):
   b=detail['origin_buff'];entry=buff_catalog.get(b['definition_id'],{})
   if entry.get('name'):return '버프 효과 · '+entry['name']
   return origin_title({'cause_type':{1:1,2:2,6:17}.get(b.get('source_type')),'cause_id':b.get('source_id',0)})
  return ''
 completed={};mission_goals={}
 # Metric mode keeps entity snapshots current but only renders card/skill windows.
 windows=[];collect=False
 for s in steps:
  if s['kind']=='mission':
   d=s['detail'];m=d['mission']
   if m['state']==1 and not d.get('observed') and (d.get('previous') or {}).get('state',0)==0:
    mission_goals[m['id']]=m['targets']
  if s['kind']=='mission' and s['detail']['mission']['state']==2:
   completed[s['detail']['mission']['id']]=s['detail']
  if action_player is not None:
   if s['kind'] not in ('change','land_change','status','hand','mission','position','death') or s['round']!=roundno:
    collect=s['kind'] in ('card','skill') and s['subject']==action_player
    if collect:
     frames=[];windows.append(frames);roundno=s['round']
  visible=collect if action_player is not None else s['round']==roundno
  origin_buff=next((b for b in entities.get(s['subject'],{}).get('buffs',[]) if b.get('instance_id')==s['detail'].get('cause_id')),None) if s['detail'].get('cause_type')==7 else None
  before={pid:named(e) for pid,e in entities.items()} if visible and s['kind'] in ('change','hand','status','position') else None
  if s.get('map_data_id')!=active_map:lands.clear();active_map=s.get('map_data_id')
  for pid in s['removed']:entities.pop(pid,None)
  for e in s['entities']:entities[e['player_id']]=e
  for land in s['lands']:lands[land['node_id']]=land['land_type']
  if not visible:continue
  detail={**s['detail'],**({'origin_buff':origin_buff} if origin_buff else {})};kind=s['kind'];subject=label(s['subject']) if s['subject'] else '';text=subject
  resolved_origin=origin_title(detail) if kind=='change' else ''
  if detail.get('recalculated_buffs'):
   titles=[]
   for b in detail['recalculated_buffs']:
    entry=buff_catalog.get(b['definition_id'],{});title=entry.get('name') or origin_title({'cause_type':{1:1,2:2,6:17}.get(b.get('source_type')),'cause_id':b.get('source_id',0)})
    if title:titles.append(title)
   if len(titles)==len(detail['recalculated_buffs']):resolved_origin=' / '.join(dict.fromkeys(titles))+' · 효과 종료'
  event_image=None
  if kind=='event':
   event_image=events.get(detail['event_id'],{}).get('image')
   text=event_choice_text(detail,event_name)
  elif kind=='start':text='경기 시작 상태'
  elif kind=='turn':text=subject+' 차례 시작'
  elif kind=='move':text=subject+' · '+str(detail['distance'])+'칸 이동'
  elif kind=='position':text=subject+' · 위치 변경'
  elif kind=='spawn':text='몬스터 등장'
  elif kind=='hand':text=subject+' · 손패 갱신'
  elif kind=='status':text=subject+' · 보유 상태 갱신'
  elif kind=='star':text=' / '.join(label(c['player_id'])+' · 스타 획득 · ★'+str(c['before'])+' → ★'+str(c['after']) for c in detail['star_changes'])
  elif kind=='mission':
   mission_detail=mission_view(detail,db,mission_goals)
   text=mission_detail['status']+' · '+mission_detail['title']+(' · '+' / '.join(mission_detail['lines']) if mission_detail['state']==1 and mission_detail['lines'] else '')
  elif kind=='land_change':text=subject+' · 발판 변경 · '+' / '.join(land_names.get(c['before'],'발판 #'+str(c['before']))+' → '+land_names.get(c['after'],'발판 #'+str(c['after'])) for c in detail.get('land_changes',[]))
  elif kind=='skill':text=subject+' · '+skills.get(detail['skill_id'],'스킬 #'+str(detail['skill_id']))
  elif kind in ('card','battle_card'):text=subject+' · '+card_names.get(detail['card_id'],'카드 연결 미확인')
  elif kind=='dice':text=subject+' · 이동 주사위 '+ ' + '.join(map(str,detail['values']))+' → '+str(detail['point'])+'칸'
  elif kind=='battle_dice':text=subject+' · '+detail['role']+' 주사위 '+str(detail['face'])
  elif kind=='chip':text=subject+' · '+('칩 새로고침' if detail['reroll'] else chips.get(detail['chip_id'],'칩 #'+str(detail['chip_id']))+' 획득')
  elif kind=='shop':text=subject+' · 상점 행동'
  elif kind=='battle':text=label(detail['attacker'])+' → '+label(detail['defender'])+(' · 반격' if detail['counter'] else ' · 전투')
  elif kind=='death':text=subject+(' · 처치' if entities.get(s['subject'],{}).get('kind')=='npc' else ' · 기절')+(' ('+label(detail['killer'])+')' if detail.get('killer') else '')
  elif kind=='change':
   text=' / '.join(label(c['player_id'])+' '+('HP' if c['stat']=='hp' else '코인')+' '+str(c['before'])+' → '+str(c['after']) for c in detail.get('changes',[])) or subject+' · 상태 변경'
  hand_updates=[];change_descriptions=[]
  if before is not None:
   after={pid:named(e) for pid,e in entities.items()};hand_updates=hand_changes(before,after)
   descriptions=visible_changes(before,after)
   for c in detail.get('changes',[]):
    if c['before']!=c['after']:descriptions[(c['player_id'],c['stat'])]=label(c['player_id'])+' · '+{'hp':'HP','gold':'코인','attack':'공격력','defense':'방어력','hp_max':'최대 HP','movement':'이동력'}.get(c['stat'],c['stat'])+' '+str(c['before'])+' → '+str(c['after'])
   # Keep the explicit source for a following hand sync in metric mode,
   # without exposing empty change rows in the replay timeline.
   source_anchor=action_player is not None and kind=='change' and detail.get('cause_type') in (1,2) and detail.get('cause_id')
   if not descriptions and not detail.get('recalculation_anchor') and not source_anchor:continue
   for (pid,key),description in descriptions.items():
    prefix=label(pid)+' · ';change_descriptions.append({'player_id':pid,'label':label(pid),'stat':key if isinstance(key,str) else key[0],'text':description[len(prefix):] if description.startswith(prefix) else description})
   text=format_change_descriptions(change_descriptions)
  # Turn rewards belong to the system even while the last NPC is active.
  # Only change the display frame, keeping the original actor for later steps.
  if kind=='change' and detail.get('cause_type')==11:
   kind='round_bonus';text='라운드 보너스'
   s={**s,'phase':'round','subject':0,'actor':0}
  # Only server-owned packets with an explicit source qualify. Keep
  # movement effects and actor-owned actions on their existing timelines.
  source=detail.get('cause_type');cid=detail.get('cause_id',0)
  if kind=='hand' and detail.get('mission_reward') and hand_updates:
   source=18;cid=detail['mission_reward']
  elif kind!='change' or s['subject'] or 'movement_node' in detail:
   source=None
  if source in (3,15,18) and cid:
   if source==18:
    name=mission_view(completed[cid],db,mission_goals)['title'] if cid in completed else ''
    text='미션 보상'+(' · '+name if name else '')
   else:
    name=event_name(cid,source)
    event_image=(map_events if source==15 or cid not in events else events).get(cid,{}).get('image')
    text=('맵 이벤트' if source==15 else '이벤트 효과')+(' · '+name if name else '')
   kind='system_effect';s={**s,'phase':'system','subject':0,'actor':0}
  buff_transitions=[]
  if before is not None:
   for pid,person in before.items():
    old={b['instance_id']:b for b in person.get('buffs',[]) if b.get('instance_id')}
    new={b['instance_id']:b for b in after.get(pid,{}).get('buffs',[]) if b.get('instance_id')}
    for uid in old.keys()|new.keys():
     a,b=old.get(uid),new.get(uid);buff=b or a
     if a is not None and b is not None and a.get('progress')==b.get('progress'):continue
     operation='추가' if a is None else '해제' if b is None else '중첩'
     descriptions=[c['text'] for c in change_descriptions if c['player_id']==pid and c['stat']=='buff' and c['text'].startswith(buff['name']+' '+operation)]
     if len(descriptions)==1:buff_transitions.append({'player_id':pid,'instance_id':uid,'name':buff['name'],'text':descriptions[0],'source_type':buff.get('source_type',0),'source_id':buff.get('source_id',0)})
  detail={**detail,'buff_transitions':buff_transitions}
  refs={}
  def reference(category,identity,name):
   if identity>0 and name and (name in text or kind=='system_effect' and any(name in d['text'] for d in change_descriptions)):refs[category,identity]={'kind':category,'definition_id':identity,'name':name,'rarity':chip_catalog.get(identity,{}).get('rarity',0) if category=='chip' else 0}
  reference('card',detail.get('card_id',0),card_names.get(detail.get('card_id',0),'') if detail.get('card_id') else '')
  reference('chip',detail.get('chip_id',0),chips.get(detail.get('chip_id',0),'') if detail.get('chip_id') else '')
  origin=detail.get('origin_buff') or {};origin_kind=detail.get('cause_type');origin_id=detail.get('cause_id',0)
  if origin_kind==7:origin_kind={1:1,2:2,6:17}.get(origin.get('source_type'));origin_id=origin.get('source_id',0)
  for category,values,code in (('card',card_names,2),('chip',chips,17)):
   if origin_kind==code and values.get(origin_id) and values[origin_id] in resolved_origin:refs[category,origin_id]={'kind':category,'definition_id':origin_id,'name':values[origin_id],'rarity':chip_catalog.get(origin_id,{}).get('rarity',0) if category=='chip' else 0}
  for change in hand_updates:
   for c in change['added']+change['removed']:reference('card',c['definition_id'],c['name'])
  if before is not None:
   for person in list(before.values())+list(after.values()):
    for c in person.get('chips',[]):reference('chip',c['definition_id'],c['name'])
  frames.append({'map_data_id':active_map,**({'event_image':event_image} if event_image else {}),'frame':s['frame'],'round':roundno,'actor':s['actor'],'phase':s.get('phase',''),'text':text,'origin_title':resolved_origin,'action_name':card_names.get(detail.get('card_id',0),'') if kind=='card' else skills.get(detail.get('skill_id',0),'') if kind=='skill' else '', 'kind':kind,'subject':s['subject'],'change_descriptions':change_descriptions,'star_changes':[{**c,'label':label(c['player_id'])} for c in detail.get('star_changes',[])],'named_items':list(refs.values()),'hand_changes':hand_updates,**({'spawned_entities':[named(e) for e in s['entities'] if e['kind']=='npc']} if kind=='spawn' else {}),**({'mission_detail':mission_detail} if kind=='mission' else {}),'card_id':detail.get('card_id',0),'chip_id':detail.get('chip_id',0),'path':detail.get('path',[]),'source_detail':detail,'stat_changes':[{**c,'label':label(c['player_id'])} for c in detail.get('changes',[])],'entities':[named(e) for e in entities.values() if e.get('alive') or e['kind']=='player'],
   'lands':[{'node_id':n,'land_type':t,'name':land_names.get(t,'발판 #'+str(t))} for n,t in lands.items()]})
 if action_player is not None:
  if action_insight is None:
   import astral_personal_data as personal
   action_insight=personal.match_insights(db,rid,owner) or {}
  contexts=action_context(steps,action_insight.get('participants',[]),action_player)
  actions={'cards':[],'skills':[],'knockouts':knockout_hits(steps,action_insight.get('participants',[]),action_player,named)}
  for window in windows:
   skill=window[0]['kind']=='skill'
   identity=window[0]['source_detail'].get('skill_id' if skill else 'card_id',0)
   for step in group_events(db,owner,rid,window,insight={}):
    if step['kind']==window[0]['kind']:
     effect=step['card_effect']
     # Grouped direct deaths already require a lethal hit and matching killer.
     for victim in effect['targets']:
      if victim['defeated'] and victim['player_id']!=action_player:victim['result_label']='처치'
     # Some hand draws are separate hand snapshots after the attributed packet.
     # Only read the immediate sync for the caster or an explicit recipient.
     allowed={action_player,*window[0]['source_detail'].get('target_ids',[])}
     people={e['player_id']:e for e in window[0]['entities']}
     linked=False
     for event in window[1:]:
      cause=event.get('source_detail',{})
      if event['kind']=='change' and identity and cause.get('cause_type')==(1 if skill else 2) and cause.get('cause_id')==identity:
       linked=True
      elif not linked:continue
      elif event['kind']=='change' and not cause.get('cause_type') and not event['stat_changes']:continue
      elif event['kind']!='hand' or event['subject'] not in allowed:break
      for change in event.get('hand_changes',[]):
       pid=change['player_id']
       if pid not in allowed or pid not in people or not (change['added'] or change['removed']):continue
       t=next((t for t in effect['targets'] if t['player_id']==pid),None)
       if t is None:
        t={k:people[pid].get(k) for k in ('player_id','label','hero_id','standing_painting_id')}
        t.update(notes=[],damage=0,healing=0,defeated=False,buff_changes=[])
        effect['targets'].append(t)
       for key,title in (('added','손패 추가'),('removed','손패 제외')):
        add_hand_result(t,title,change[key],key=='removed')
     enrich_action(effect['targets'],people,contexts[window[0]['frame']],event_name,window)
     actions['skills' if skill else 'cards'].append((step['round'],identity,effect['targets']))
  participant=next((p for p in action_insight.get('participants',[]) if p['player_id']==action_player),None)
  if participant:actions['damage_packets']=damage_packets(steps,participant,named)
  return actions
 grouped=group_events(db,owner,rid,frames)
 root=catalog.data_root(db);layouts=[];indices={};available=[]
 try:
  cache=json.loads((root/'plugin-replay-maps.json').read_text(encoding='utf8'));meta=json.loads((root/'plugin-game-catalog.json').read_text(encoding='utf8'))
  if cache.get('schema')==1 and cache.get('complete') is True and cache.get('source')=='live_scene_replay_layouts' and cache.get('game_version')==meta.get('game_version'):
   available=cache.get('layouts',[]) or []
 except (OSError,ValueError,TypeError,KeyError):pass
 # A board can change inside a turn. Share coordinates across matching snapshots.
 for sequence,step in enumerate(grouped):
  step['sequence']=sequence
  key=(step['map_data_id'],frozenset(n['node_id'] for n in step['lands']))
  if key not in indices:
   indices[key]=len(layouts)
   layouts.append({'nodes':replay_nodes(available,value['map_id'],*key)})
  step['layout_index']=indices[key]
 nodes=layouts[0]['nodes'] if len(layouts)==1 else []
 return {'replay_id':rid,'ready':True,'round':roundno,'rounds':rounds,'nodes':nodes,'layouts':layouts if len(layouts)>1 else [],'steps':grouped,'note':'' if layouts and all(l['nodes'] for l in layouts) else '이 맵의 좌표가 아직 없습니다. 해당 맵의 경기나 리플레이 장면에서 자동으로 준비됩니다.'}

def replay_nodes(available,map_id,data_id,land_ids):
 choices=[v for v in available if isinstance(v,dict) and v.get('map_data_id')==data_id and v.get('map_id',0) in (0,map_id)]
 choices.sort(key=lambda v:v.get('map_id',0)==map_id,reverse=True)
 for layout in choices:
  nodes=[];seen=set()
  for n in layout.get('nodes') or []:
   if not isinstance(n,dict) or type(n.get('node_id')) is not int or n['node_id'] in seen or not all(type(n.get(k)) in (int,float) and math.isfinite(n[k]) for k in ('x','y')):break
   seen.add(n['node_id']);nodes.append({'node_id':n['node_id'],'x':n['x'],'y':n['y'],'neighbors':n.get('neighbors',[])})
  else:
   if seen==land_ids:return nodes
 return []

def format_change_descriptions(changes):
 people={}
 for c in changes:people.setdefault((c['player_id'],c['label']),[]).append(c['text'])
 return '\n'.join(name+' · '+' / '.join(values) for (pid,name),values in people.items())

def visible_changes(before,after):
 """Compare displayed values, not packet/instance IDs or synchronization flags."""
 from collections import Counter
 result={}
 def buffs(person):
  values={}
  for b in person.get('buffs',[]):
   key=(b['definition_id'],b.get('property_key',''),b['name']);count,progress=values.get(key,(0,0));values[key]=(count+1,progress+b.get('progress',0))
  return values
 for pid in before.keys()&after.keys():
  a,b=before[pid],after[pid];label=b.get('label','대상 #'+str(pid))+' · '
  for key,name in (('hp','HP'),('hp_max','최대 HP'),('gold','코인'),('attack','공격력'),('defense','방어력'),('movement','이동력')):
   if a.get(key)!=b.get(key):result[pid,key]=label+name+' '+str(a.get(key,'?'))+' → '+str(b.get(key,'?'))
  if a.get('node')!=b.get('node'):result[pid,'node']=label+'위치 변경'
  old,new=buffs(a),buffs(b)
  for key in sorted(old.keys()|new.keys()):
   x,y=old.get(key),new.get(key);name=key[2]
   if x==y:continue
   message=name+(' 추가'+(' · 중첩 '+str(y[1]) if y[1]>0 else '') if x is None else ' 해제' if y is None else ' 중첩 '+str(x[1])+' → '+str(y[1]) if x[1]!=y[1] else ' 개수 '+str(x[0])+' → '+str(y[0]))
   result[pid,('buff',key)]=label+message
  old=Counter();new=Counter();names={}
  for person,counts in ((a,old),(b,new)):
   for chip in person.get('chips',[]):counts[chip['definition_id']]+=chip.get('count',1);names[chip['definition_id']]=chip['name']
  for key in old.keys()|new.keys():
   if old[key]!=new[key]:result[pid,('chip',key)]=label+names[key]+' · 수량 '+str(old[key])+' → '+str(new[key])
  if (a.get('hero_id'),a.get('standing_painting_id'))!=(b.get('hero_id'),b.get('standing_painting_id')):result[pid,'appearance']=label+'캐릭터 정보 변경'
 for change in hand_changes(before,after):
  def names(items):return ' / '.join(c['name']+(' ×'+str(c['count']) if c['count']>1 else '') for c in items)
  parts=[word+': '+names(change[key]) for key,word in (('added','추가'),('removed','제외')) if change[key]]
  result[change['player_id'],'cards']=change['label']+' · 손패 변경 · '+' · '.join(parts)
 return result

def hand_changes(before,after):
 from collections import Counter
 result=[]
 for pid in sorted(before.keys()&after.keys()):
  a,b=before[pid],after[pid];old=Counter(c['definition_id'] for c in a.get('cards',[]));new=Counter(c['definition_id'] for c in b.get('cards',[]));names={c['definition_id']:c.get('name','카드 #'+str(c['definition_id'])) for person in (a,b) for c in person.get('cards',[])}
  if old==new:continue
  def items(counts):return [{'definition_id':i,'name':names[i],'count':n} for i,n in sorted(counts.items()) if n>0]
  result.append({'player_id':pid,'label':b.get('label','대상 #'+str(pid)),'added':items(new-old),'removed':items(old-new)})
 return result

def group_origin_changes(frames):
 result=[];i=0
 while i<len(frames):
  first=frames[i];detail=first.get('source_detail',{});end=i+1;included=None
  movement=any(c['stat']=='movement' for c in first.get('stat_changes',[]))
  if first['kind']=='change' and movement and first.get('origin_title'):
   if detail.get('recalculated_buffs'):
    for j in range(i+1,min(i+4,len(frames))):
     if frames[j].get('source_detail',{}).get('recalculation_anchor')==first['frame']:end=j+1;included=set(detail.get('recalculation_members',[]));break
   else:
    while end<len(frames):
     step=frames[end];sd=step.get('source_detail',{})
     if step['kind']!='change' or step.get('subject')!=first.get('subject') or step.get('round')!=first.get('round') or step['frame']-frames[end-1]['frame']>3 or (sd.get('cause_type'),sd.get('cause_id'))!=(detail.get('cause_type'),detail.get('cause_id')):break
     end+=1
  if end>i+1:
   members=[s for s in frames[i:end] if included is None or s['frame'] in included];extras=[s for s in frames[i:end] if included is not None and s['frame'] not in included]
   group={**members[-1],'origin_title':first['origin_title'],'source_detail':detail,'kind':'change','subject':first['subject'],'actor':first['actor'],'text':first['origin_title']}
   group['internal_events']=[{**{k:e.get(k,[] if k in ('stat_changes','named_items','change_descriptions') else 0 if k in ('card_id','chip_id') else '') for k in ('frame','kind','text','card_id','chip_id','stat_changes','named_items','change_descriptions')}} for m in members for e in m.get('internal_events',[m])]
   group['stat_changes']=[c for e in group['internal_events'] for c in e['stat_changes']];result.extend(group_origin_changes(extras));result.append(group)
  elif not detail.get('recalculation_anchor') or first.get('stat_changes') or first.get('change_descriptions'):result.append(first)
  i=end
 return result

def group_buff_changes(frames):
 """Join only an explicit buff-instance cause to its visible transition."""
 def matching(effect,removal):
  cause=effect.get('source_detail',{});removed=removal.get('source_detail',{}).get('buff_transitions',[])
  if cause.get('cause_type')!=7 or not cause.get('cause_id'):return []
  stats=effect.get('stat_changes',[])
  if not stats or any(c['stat'] not in ('attack','defense','hp_max','movement') for c in stats):return []
  matches=[b for b in removed if b['instance_id']==cause['cause_id']]
  return matches if matches and all(c['player_id'] in {b['player_id'] for b in matches} for c in stats) else []
 result=[];i=0
 while i<len(frames):
  first=frames[i];members=[first];matches=[]
  if first['kind']=='change':
   matches=matching(first,first)
   if not matches and i+1<len(frames):
    other=frames[i+1]
    if other['kind']=='change' and 0<other['frame']-first['frame']<=2 and all(other.get(k)==first.get(k) for k in ('round','actor','phase')):
     for effect,removal in ((first,other),(other,first)):
      found=matching(effect,removal)
      if found and not removal.get('stat_changes'):
       matches=found;members.append(other);break
  if matches:
   group={**members[-1]};group['buff_change_title']=' / '.join(dict.fromkeys(b['text'] for b in matches))
   group['stat_changes']=[c for m in members for c in m.get('stat_changes',[])]
   group['change_descriptions']=[c for m in members for c in m.get('change_descriptions',[]) if not (c['stat']=='buff' and any(c['player_id']==b['player_id'] and c['text']==b['text'] for b in matches))]
   group['internal_events']=[{**{k:m.get(k,[] if k in ('stat_changes','named_items') else 0 if k in ('card_id','chip_id') else '') for k in ('frame','text','kind','card_id','chip_id','stat_changes','named_items')},'change_descriptions':[c for c in m.get('change_descriptions',[]) if c in group['change_descriptions']]} for m in members]
   effect=next(m for m in members if m.get('stat_changes'));group['source_detail']=effect['source_detail'];group['subject']=matches[0]['player_id']
   group['text']=group['buff_change_title'];result.append(group)
  else:result.append(first)
  i+=len(members)
 return result

def buff_deltas(before_entities,after_entities):
 old={e['player_id']:e for e in before_entities};changes=[]
 def identity(buff):return ('instance',buff['instance_id']) if buff.get('instance_id') else ('property',buff.get('property_key')) if buff.get('property_key') else None
 for person in after_entities:
  pid=person['player_id'];previous=old.get(pid,{})
  a={identity(v):v for v in previous.get('buffs',[]) if identity(v)};b={identity(v):v for v in person.get('buffs',[]) if identity(v)}
  for uid in a.keys()|b.keys():
   before=a.get(uid);after=b.get(uid);buff=after or before
   stacks=any(v and v.get('progress',0)>0 for v in (before,after))
   x=before.get('progress',0) if before and stacks else 1 if before else 0;y=after.get('progress',0) if after and stacks else 1 if after else 0
   if x!=y:changes.append({'player_id':pid,'label':person['label'],'definition_id':buff['definition_id'],'name':buff['name'],'before':x,'after':y})
 return changes

def direct_action_buff(step,first):
 """Source-less buff containers carry their own explicit effect origin."""
 detail=step.get('source_detail',{});changes=detail.get('buff_transitions',[])
 if step['kind']!='change' or detail.get('cause_type') or detail.get('cause_id') or step.get('stat_changes') or not changes:return False
 if first['kind']=='event':origin=3;identity=first['source_detail']['event_id']
 else:origin=2 if first['kind']=='card' else 1;identity=first['card_id'] if origin==2 else first['source_detail']['skill_id']
 targets=first.get('source_detail',{}).get('target_ids') or [first['subject']]
 descriptions=step.get('change_descriptions',[])
 return bool(descriptions) and all(b.get('source_type')==origin and b.get('source_id')==identity and b['player_id'] in targets for b in changes) and all(c['stat']=='buff' and any(c['player_id']==b['player_id'] and c['text']==b['text'] for b in changes) for c in descriptions)

def verified_kill_credit(step,killer,killed):
 reward=step.get('source_detail',{}).get('kill_reward') or {};victims=set(reward.get('victim_ids',[]))
 stats=step.get('stat_changes',[])
 return reward.get('killer')==killer and bool(victims) and victims<=killed and bool(stats) and all(c['player_id']==killer and c['stat']=='gold' and c['after']>c['before'] for c in stats) and all(c['stat']=='gold' for c in step.get('change_descriptions',[]))

def group_movement_kills(frames):
 result=[];i=0
 while i<len(frames):
  first=frames[i];detail=first.get('source_detail',{});included={i};killed=set();end=i+1
  lethal={c['player_id'] for c in first.get('stat_changes',[]) if c['stat']=='hp' and c['before']>0 and c['after']<=0}
  if first['kind']=='change' and detail.get('movement_node') is not None and lethal:
   scan=i+1
   while scan<len(frames):
    step=frames[scan];sd=step.get('source_detail',{})
    if step.get('round')!=first.get('round') or step['frame']-first['frame']>64:break
    if step['kind']=='death' and step['subject'] in lethal and sd.get('killer')==first['subject']:
     killed.add(step['subject']);included.add(scan);end=scan+1
    elif step['kind']=='change' and killed:
     if verified_kill_credit(step,first['subject'],killed):
      included.add(scan);end=scan+1
    elif step['kind'] not in ('mission','status','hand'):break
    scan+=1
  if not killed:result.append(first);i+=1;continue
  members=[frames[j] for j in range(i,end) if j in included];extras=[frames[j] for j in range(i,end) if j not in included]
  group={**members[-1],'kind':'change','subject':first['subject'],'actor':first['actor'],'text':'이동 중 공격','movement_kills':sorted(killed),'source_detail':detail}
  group['internal_events']=[{**{k:e.get(k,[] if k in ('stat_changes','named_items','change_descriptions') else 0 if k in ('card_id','chip_id') else '') for k in ('frame','kind','text','card_id','chip_id','stat_changes','named_items','change_descriptions')}} for m in members for e in m.get('internal_events',[m])]
  group['stat_changes']=[c for e in group['internal_events'] for c in e['stat_changes']]
  result.extend(group_movement_kills(extras));result.append(group);i=end
 return result

def group_events(db,owner,rid,frames,insight=None):
 """Collapse encounters/visits, retaining their exact internal chronology."""
 import astral_personal_data as personal
 import astral_overlay_data as overlay
 if insight is None:insight=personal.match_insights(db,rid,owner) or {}
 people={p['player_id']:p for p in insight.get('participants',[])};panels={}
 def panel(pid,index):
  key=(pid,index)
  if key not in panels:panels[key]=overlay._metric_records(db,owner,rid,pid,index,insight) or {}
  return panels[key]
 frames=group_movement_kills(group_buff_changes(group_origin_changes(frames)))
 # Reuse the existing selection parser/presentation, joined by the exact
 # SelectRelic response frame and participant, never by turn or chip name.
 import astral_chip_stats as chip_stats
 chip_panels={}
 for step in frames:
  if step['kind']!='chip' or step.get('source_detail',{}).get('reroll'):continue
  pid=step['subject']
  if pid not in chip_panels:
   values=people.get(pid,{}).get('chips',{})
   chip_panels[pid]=chip_stats.panel([values],1,'replay','칩 선택',db=db,match=True)['items'] if values else []
  matches=[item for item in chip_panels[pid] if item.get('selection_id')==step['frame'] and item['chip_id']==step['chip_id']]
  if len(matches)==1:step['chip_detail']=matches[0]
 groups=[];i=0
 while i<len(frames):
  first=frames[i];kind=first['kind'];end=i+1;ids=[];focus=first['subject'];included=None
  mission_start=kind=='mission' and first.get('mission_detail',{}).get('status')=='미션 시작'
  if mission_start:
   while end<len(frames) and frames[end]['kind']=='mission' and frames[end].get('mission_detail',{}).get('status')=='미션 시작':end+=1
  elif kind=='event':
   eid=first['source_detail']['event_id']
   while end<len(frames):
    step=frames[end];sd=step.get('source_detail',{})
    if step['round']!=first['round'] or step['kind'] not in ('change','system_effect') or not (sd.get('cause_type')==3 and sd.get('cause_id')==eid or direct_action_buff(step,first)):break
    end+=1
   # The spawn sequence can include one initialization packet per NPC.
   if end==i+1:
    last=first['frame']+int(first['source_detail'].get('selected',False))
    while end<len(frames) and frames[end]['kind']=='spawn' and frames[end]['round']==first['round'] and frames[end]['frame']-last<=(2 if frames[end]['source_detail'].get('initialized') else 1):
     last=frames[end]['frame'];end+=1
  elif kind=='spawn':
   while end<len(frames) and frames[end]['kind']=='spawn':end+=1
  elif kind=='chip' and not first.get('source_detail',{}).get('reroll'):
   while end<len(frames):
    step=frames[end];cause=step.get('source_detail',{})
    if step['kind']!='change' or step.get('round')!=first.get('round') or step.get('subject')!=focus or cause.get('cause_type')!=17 or cause.get('cause_id')!=first['chip_id']:break
    end+=1
  elif kind=='battle':
   d=first['source_detail'];pair={d['attacker'],d['defender']};ids=[d['battle_id']]
   focus=owner if owner in pair else next((pid for pid in (d['attacker'],d['defender']) if pid in people),focus)
   while end<len(frames):
    step=frames[end];sd=step['source_detail']
    if step['kind']=='battle' and sd.get('counter') and {sd['attacker'],sd['defender']}==pair:ids.append(sd['battle_id'])
    elif step['kind'] in ('battle_card','battle_dice','death') and step['subject'] in pair:pass
    # Combat can trigger buffs/hand updates on spectators too. These do not
    # end the encounter; cutting here orphaned its later cards and dice.
    elif step['kind'] in ('change','hand','status'):pass
    else:break
    end+=1
  elif kind in ('card','skill'):
   # A matching direct card cause is the anchor. Hand synchronizations may
   # intervene, but unrelated/proc effects must remain separate records.
   scan=end;lethal=set();killed=set();cause_type=2 if kind=='card' else 1;cause_id=first['card_id'] if kind=='card' else first['source_detail']['skill_id'];included={i}
   while scan<len(frames):
    step=frames[scan];sd=step['source_detail']
    if step['kind']=='hand' and step['subject']==focus:included.add(scan);scan+=1;end=scan;continue
    # Card consumption also sends a source-less bookkeeping update. It is
    # transparent only when it changes none of the reconstructed state.
    if step['kind']=='change' and step['subject']==focus and not sd.get('cause_type') and not sd.get('cause_id') and not step.get('stat_changes') and step['entities']==frames[scan-1]['entities'] and step['lands']==frames[scan-1]['lands']:
     included.add(scan);scan+=1;end=scan;continue
    if direct_action_buff(step,first):pass
    elif cause_id>0 and step['kind'] in ('change','land_change') and sd.get('cause_type')==cause_type and sd.get('cause_id')==cause_id:
     lethal.update(c['player_id'] for c in step.get('stat_changes',[]) if c['stat']=='hp' and c['before']>0 and c['after']<=0)
    elif step['kind']=='death' and step['subject'] in lethal and sd.get('killer')==focus:lethal.remove(step['subject']);killed.add(step['subject'])
    elif step['kind']=='change' and verified_kill_credit(step,focus,killed):pass
    elif step['kind'] in ('change','land_change','status','hand','mission','position'):scan+=1;continue
    else:break
    included.add(scan);scan+=1;end=scan
  elif kind=='shop':
   while end<len(frames):
    step=frames[end]
    if step['kind']=='shop' and step['subject']==focus:pass
    elif step['kind']=='change' and step.get('actor')==first.get('actor'):pass
    elif step['kind']=='hand' and step['subject']==focus:pass
    else:break
    end+=1
  if kind in ('battle','shop','card','skill','spawn') or kind in ('chip','event') and end>i+1 or mission_start:
   members=[frames[j] for j in range(i,end) if included is None or j in included]
   extras=[frames[j] for j in range(i,end) if included is not None and j not in included]
   group={**frames[end-1],**{k:first[k] for k in ('kind','text','subject','actor')}}
   group.pop('buff_change_title',None)
   group.pop('origin_title',None)
   group['internal_events']=[{**{k:s[k] for k in ('frame','text','kind','card_id','chip_id','stat_changes')},'named_items':s.get('named_items',[]),'change_descriptions':s.get('change_descriptions',[])} for member in members for s in member.get('internal_events',[member])]
   group['named_items']=first.get('named_items',[])
   group['action_name']=first.get('action_name','')
   if mission_start:
    group['mission_starts']=[step['mission_detail'] for step in frames[i:end]];group['text']='미션 시작'
    group.pop('mission_detail',None)
   group['card_id']=first['card_id'] if kind=='card' else 0;group['chip_id']=first['chip_id'] if kind=='chip' else 0;group['path']=[];group['stat_changes']=[];group['star_changes']=[];group['hand_changes']=[];group['source_detail']=first['source_detail']
   if kind=='event':
    group['phase']=first.get('phase','')
    group['event_image']=first.get('event_image')
    group['effect_buff_changes']=buff_deltas(first['entities'],group['entities'])
    group['hand_changes']=hand_changes({e['player_id']:e for e in first['entities']},{e['player_id']:e for e in group['entities']})
    group['spawned_entities']=[e for member in members for e in member.get('spawned_entities',[])]
   if kind=='chip':
    if first.get('chip_detail'):group['chip_detail']=first['chip_detail']
    group['effect_buff_changes']=buff_deltas(first['entities'],group['entities'])
   if kind in ('card','skill'):
    changes=[]
    for j in range(i+1,end):
     if included is not None and j not in included:continue
     step=frames[j];cause=step.get('source_detail',{})
     if step['kind']=='change' and (direct_action_buff(step,first) or cause.get('cause_type')==(2 if kind=='card' else 1) and cause.get('cause_id')==(first['card_id'] if kind=='card' else first['source_detail']['skill_id'])):
      # Compare each attributed packet to its immediate predecessor. A
      # foreign proc between direct effects must not enter this delta.
      changes.extend(buff_deltas(frames[j-1]['entities'],step['entities']))
    group['effect_buff_changes']=changes
   if kind=='spawn':
    spawned={e['player_id']:e for step in frames[i:end] for e in step.get('spawned_entities',[])}
    group['spawned_entities']=list(spawned.values());group['text']='몬스터 '+str(len(spawned))+'마리 등장' if spawned else first['text']
   if kind in ('card','skill'):
    group['card_effect']=card_effect(first,frames[end-1],members,has_unlinked=bool(extras))
    for target in group['card_effect']['targets']:
     target['buff_changes']=[b for b in group['effect_buff_changes'] if b['player_id']==target['player_id']]
     target['notes']=[note for note in target['notes'] if not any(note.startswith(b['name']+' ') for b in target['buff_changes'])]
    totals=group['card_effect'];parts=[]
    if totals['damage']:parts.append('피해 '+str(totals['damage']))
    if totals['healing']:parts.append('회복 '+str(totals['healing']))
    for result in ('처치','기절'):
     count=sum(t.get('result_label')==result for t in totals['targets'])
     if count:parts.append(result+' '+str(count)+'명')
    if len(totals['targets'])>1:parts.insert(0,str(len(totals['targets']))+'명 대상')
    targets=group['card_effect']['targets'];target_text=' → '+' / '.join(t['label'] for t in targets) if targets else ''
    group['text']=first['text']+target_text+(' · '+' · '.join(parts) if parts else '')
   if kind=='battle':
    group['battle_log']=battle_log(group['internal_events'])
    matches=[b for b in panel(focus,4).get('battle_details',[]) if set(ids)=={p['battle_id'] for p in b.get('phases',[])}]
    if len(matches)==1:group['battle_detail']=matches[0]
   if extras:groups.extend(group_events(db,owner,rid,extras,insight))
   groups.append(group)
  else:groups.append(first)
  i=end
 # Never shift a shop detail onto the wrong visit when the counts disagree.
 for pid in {s['subject'] for s in groups if s['kind']=='shop'}:
  current=[s for s in groups if s['kind']=='shop' and s['subject']==pid];visits=people.get(pid,{}).get('shops') or []
  if not current:continue
  roundno=current[0]['round'];indices=[i for i,v in enumerate(visits) if v['round']==roundno]
  if len(indices)!=len(current):continue
  details=panel(pid,20)
  for group,index in zip(current,indices):
   if index>=len(details.get('rows',[])):continue
   row=details['rows'][index];group['text']='상점 방문'
   group['shop_detail']={'rows':[row],'shop_details':[details['shop_details'][index]],'shop_visuals':[details['shop_visuals'][index]]}
 for s in groups:
  s.pop('source_detail',None)
  if s['kind']=='shop':s['text']='상점 방문'
 return groups

def battle_log(events):
 result=[]
 for event in events:
  hp=[c for c in event.get('stat_changes',[]) if c['stat']=='hp']
  if not hp:result.append(event);continue
  if event.get('change_descriptions'):
   descriptions=[c for c in event['change_descriptions'] if c['stat']!='hp']
   if descriptions:result.append({**event,'text':format_change_descriptions(descriptions),'stat_changes':[c for c in event['stat_changes'] if c['stat']!='hp']})
   continue
  descriptions={c.get('label','대상 #'+str(c['player_id']))+' · HP '+str(c['before'])+' → '+str(c['after']) for c in hp}
  text=' / '.join(part for part in event['text'].split(' / ') if part not in descriptions)
  if not text:continue
  result.append({**event,'text':text,'stat_changes':[c for c in event['stat_changes'] if c['stat']!='hp']})
 return result

def mission_view(detail,db,mission_goals=None):
 import re
 m=detail['mission'];previous=detail.get('previous');state=m['state'];observed=detail.get('observed',False)
 status={0:'미션 대기',1:'미션 진행',2:'미션 달성',3:'미션 실패'}.get(state,'미션 상태')
 if observed:status+=' 상태 확인'
 elif previous is None and state==1:status='미션 시작'
 title=catalog.names('missions',db).get(m['id'],'미션 이름 미확인');title=re.sub(r'<[^>]*>','',title)
 if re.search(r'\{\d+(?:[^}]*)\}',title):
  monster_names=catalog.names('monsters',db);arguments=[]
  goals=(mission_goals or {}).get(m['id'],[])
  for index,t in enumerate(m['targets']):
   if t['type']==1:
    arguments.extend(monster_names.get(i,'몬스터') for i in t['ids'])
   elif t['type'] in (2,3) and index<len(goals):
    goal=goals[index]
    if goal['type']==t['type'] and goal['ids']==t['ids'] and goal['value']>0:arguments.append(str(goal['value']))
  for index,name in reversed(list(enumerate(arguments))):title=title.replace('{'+str(index)+'}',name)
  if re.search(r'\{\d+(?:[^}]*)\}',title):
   catalog.report_missing('mission_formats',m['id'],db)
   title=re.sub(r'\{\d+[^}]*\}(?:개|중첩)?','',title)
   title=' '.join(title.split()) or '미션 이름 미확인'
 monsters=catalog.names('monsters',db);lines=[]
 # Some game-formatted mission titles retain only the verb.
 if title.strip()=='처치':
  targets=m['targets'] or (mission_goals or {}).get(m['id'],[]) or (previous or {}).get('targets',[])
  ids=dict.fromkeys(i for t in targets if t['type']==1 for i in t['ids'])
  title=(' / '.join(dict.fromkeys(monsters.get(i,'몬스터') for i in ids)) or '몬스터')+' 처치'
 old=(previous or {}).get('targets',[])
 for index,t in enumerate(m['targets']):
  ids=t['ids'];kind=t['type']
  if kind==1:
   target=' / '.join(monsters.get(i,'몬스터') for i in ids)
   label=(target+' · ' if target else '')+'남은 처치'
  else:label={2:'남은 수집 수량',3:'남은 중첩',4:'남은 목표'}.get(kind,'조건 값')
  before=old[index] if index<len(old) and old[index]['type']==kind and old[index]['ids']==ids else None
  value=(str(before['value'])+' → ' if before and before['value']!=t['value'] else '')+str(t['value'])
  lines.append(label+' '+value)
 if status=='미션 시작' and len(m['targets'])==1:
  goal=m['targets'][0];count=goal['value']
  if goal['type']==1 and count>0 and not re.search(r'\d+\s*(?:마리|회|명)',title):
   if title.endswith(' 처치') and len(goal['ids'])==1:title=title[:-3]+f' {count}마리 처치'
   else:title+=f' · 처치 목표 {count}'
  elif goal['type'] in (2,3) and count>0 and not re.search(rf'(?<!\d){count}(?!\d)',title):
   title+=f' · {count}'+('개' if goal['type']==2 else '중첩')
 return {'title':title,'status':status,'state':state,'observed':observed,'lines':lines}

def card_effect(first,last,events,has_unlinked=False):
 """Shared card/skill summary: explicit effects, never adjacent rewards."""
 before={e['player_id']:e for e in first['entities']};after={e['player_id']:e for e in last['entities']};targets={}
 def target(pid):
  if pid not in targets:
   person=before.get(pid) or after.get(pid) or {'player_id':pid,'label':'대상 #'+str(pid)}
   targets[pid]={k:person.get(k,0 if k!='label' else '') for k in ('player_id','hero_id','standing_painting_id','label')}
   targets[pid].update(damage=0,healing=0,defeated=False,notes=[])
  return targets[pid]
 for pid in first.get('source_detail',{}).get('target_ids',[]):target(pid)
 for event in events[1:]:
  for c in event.get('stat_changes',[]):
   t=target(c['player_id']);key=c['stat'];t.setdefault(key+'_before',c['before']);t[key+'_after']=c['after']
   if key=='hp':t['damage']+=max(0,c['before']-c['after']);t['healing']+=max(0,c['after']-c['before'])
   elif key in ('attack','defense','hp_max','movement'):t['notes'].append({'attack':'공격력','defense':'방어력','hp_max':'최대 HP','movement':'이동력'}[key]+' '+str(c['before'])+' → '+str(c['after']))
  if event['kind']=='death':
   t=target(event['subject']);t['defeated']=True;t['result_label']='처치' if before.get(event['subject'],{}).get('kind')=='npc' else '기절'
 described=any(e.get('change_descriptions') for e in events[1:] if e['kind'] in ('change','land_change'))
 if described:
  for event in events[1:]:
   if event['kind'] not in ('change','land_change'):continue
   for c in event.get('change_descriptions',[]):
    if c['stat'] in ('buff','node'):target(c['player_id'])['notes'].append(c['text'])
 for pid in (before.keys()|after.keys()) if not described and not has_unlinked else ():
  a=before.get(pid,{});b=after.get(pid,{})
  if not b:continue
  if 'node' in a and 'node' in b and a['node']!=b['node']:target(pid)['notes'].append('위치 변경')
  old={(v['definition_id'],v.get('instance_id',v.get('property_key',0))):v for v in a.get('buffs',[])};new={(v['definition_id'],v.get('instance_id',v.get('property_key',0))):v for v in b.get('buffs',[])}
  for identity in old.keys()|new.keys():
   x=old.get(identity);y=new.get(identity)
   if x==y:continue
   v=y or x;name=v['name']
   target(pid)['notes'].append(name+(' 추가' if x is None else ' 해제' if y is None else ' '+str(x.get('progress',0))+' → '+str(y.get('progress',0))))
 values=list(targets.values())
 return {'caster':before.get(first['subject']),'targets':values,'damage':sum(t['damage'] for t in values),'healing':sum(t['healing'] for t in values),'defeated':sum(t['defeated'] for t in values)}
