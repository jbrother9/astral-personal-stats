"""Background worker for the in-game plugin. No capture, Steam login or admin required."""
import argparse,contextlib,datetime,hashlib,json,os,pathlib,sqlite3,struct,sys,time,urllib.error,traceback
import astral_worker_storage as collector
import astral_paths as paths
import astral_personal_data as personal
import astral_replay as replay
import astral_overlay_data as overlay
import astral_card_stats as cards
import astral_collection_status as collection_status
import astral_replay_view as replay_view
from astral_worker_lifetime import ParentLifetime

SCHEMA=1

def request_value(obj):
 if not isinstance(obj,dict) or obj.get('schema')!=1 or obj.get('source')!='astral-personal-mod':raise ValueError('Unsupported request schema')
 for key in ('owner_id','room_id','start_time'):
  if type(obj.get(key)) is not int:raise ValueError('Invalid request number')
 owner,room,start=obj['owner_id'],obj['room_id'],obj['start_time']
 if not 0<owner<2**63 or not 0<room<1000000 or not 1000000000<=start<=4102444800:raise ValueError('Request number outside limits')
 if obj.get('reason') not in ('finish','left_room','history'):raise ValueError('Invalid request reason')
 if obj.get('replay_id')!=str(start*1000000+room):raise ValueError('Replay candidate mismatch')
 return obj

def init(store):
 store.db.execute('''CREATE TABLE IF NOT EXISTS plugin_requests(
 replay_id TEXT NOT NULL,owner_id INTEGER NOT NULL,room_id INTEGER NOT NULL,start_time INTEGER NOT NULL,
 reason TEXT NOT NULL,status TEXT NOT NULL,attempts INTEGER NOT NULL DEFAULT 0,next_try REAL NOT NULL DEFAULT 0,error TEXT,
 PRIMARY KEY(replay_id,owner_id))''');store.db.execute('CREATE TABLE IF NOT EXISTS plugin_land_layout_revisions(owner_id INTEGER NOT NULL,map_id INTEGER NOT NULL,signature TEXT NOT NULL,PRIMARY KEY(owner_id,map_id))');store.db.commit()
 store.db.execute('CREATE TABLE IF NOT EXISTS plugin_reanalysis_downloads(replay_id TEXT NOT NULL,owner_id INTEGER NOT NULL,target TEXT NOT NULL,PRIMARY KEY(replay_id,owner_id))');store.db.commit()


def stale_matches(store,owner,include_failed=False):
 return store.db.execute('''SELECT m.replay_id FROM personal_matches m
 LEFT JOIN personal_card_stats c ON c.replay_id=m.replay_id AND c.owner_id=m.owner_id
 WHERE m.owner_id=? AND (c.version IS NULL OR c.version<? OR m.analysis_version<?
 OR NOT EXISTS (SELECT 1 FROM personal_appearances a WHERE a.replay_id=m.replay_id AND a.owner_id=m.owner_id)
 OR NOT EXISTS (SELECT 1 FROM personal_match_insights i WHERE i.replay_id=m.replay_id AND i.owner_id=m.owner_id AND i.version>=?)
 OR NOT EXISTS (SELECT 1 FROM personal_replay_views v WHERE v.replay_id=m.replay_id AND v.owner_id=m.owner_id AND v.version>=?))
 AND NOT EXISTS (SELECT 1 FROM plugin_requests q WHERE q.replay_id=m.replay_id AND q.owner_id=m.owner_id
 AND (q.status='excluded' OR (q.status='failed' AND ?=0)))
 ORDER BY m.finished_at DESC''',
 (owner,cards.VERSION,personal.VERSION,personal.INSIGHTS_VERSION,replay_view.VERSION,int(include_failed))).fetchall()

def queue_missing_reanalysis(store,state):
 if not state or state.get('owner_verified') is not True:return 0
 owner=state.get('owner_id')
 if type(owner) is not int or owner<=0:return 0
 target=f'{personal.VERSION}:{cards.VERSION}:{personal.INSIGHTS_VERSION}:{replay_view.VERSION}'
 rows=stale_matches(store,owner,include_failed=True)
 queued=0
 with store.db:
  for (rid,) in rows:
   if not replay.valid_id(rid) or (store.root/'replays'/rid).is_file():continue
   start,room=divmod(int(rid),1000000)
   if not 1000000000<=start<=4102444800 or not 0<room<1000000:continue
   old=store.db.execute('SELECT status FROM plugin_requests WHERE replay_id=? AND owner_id=?',(rid,owner)).fetchone()
   if old and old[0]=='excluded':continue
   marker=store.db.execute('SELECT target FROM plugin_reanalysis_downloads WHERE replay_id=? AND owner_id=?',(rid,owner)).fetchone()
   if old and old[0]=='failed' and marker and marker[0]==target:continue
   if old and old[0]=='pending' and marker and marker[0]==target:continue
   # Preserve the current backoff/attempt count; do not reset retries every loop.
   if not old:
    store.db.execute("INSERT INTO plugin_requests(replay_id,owner_id,room_id,start_time,reason,status) VALUES (?,?,?,?,'history','pending')",(rid,owner,room,start));queued+=1
   elif old[0]!='pending':
    store.db.execute("UPDATE plugin_requests SET status='pending',attempts=0,next_try=0,error=NULL WHERE replay_id=? AND owner_id=?",(rid,owner));queued+=1
   store.db.execute('INSERT OR REPLACE INTO plugin_reanalysis_downloads VALUES (?,?,?)',(rid,owner,target))
 return queued

def accept(store,obj):
 obj=request_value(obj);rid,owner=obj['replay_id'],obj['owner_id']
 old=store.db.execute('SELECT status,reason FROM plugin_requests WHERE replay_id=? AND owner_id=?',(rid,owner)).fetchone()
 with store.db:
  if old is None:
   store.db.execute("INSERT INTO plugin_requests(replay_id,owner_id,room_id,start_time,reason,status) VALUES (?,?,?,?,?,'pending')",(rid,owner,obj['room_id'],obj['start_time'],obj['reason']))
  elif old[0]=='failed' and old[1]=='left_room' and obj['reason'] in ('finish','history'):
   store.db.execute("UPDATE plugin_requests SET status='pending',attempts=0,next_try=0,error=NULL,reason=? WHERE replay_id=? AND owner_id=?",(obj['reason'],rid,owner))


def consume_inbox(store):
 folder=store.root/'plugin-inbox';folder.mkdir(exist_ok=True)
 for file in sorted(folder.glob('*.json'))[:100]:
  try:
   if file.stat().st_size>16384:raise ValueError('Request too large')
   obj=request_value(json.loads(file.read_text(encoding='utf-8-sig')));accept(store,obj)
   # No secrets are logged; the durable request is already in SQLite.
   file.unlink()
  except (ValueError,OSError,TypeError):
   collector.say('Invalid plugin request retained with .invalid suffix: '+file.name)
   try:file.rename(file.with_suffix('.invalid'))
   except OSError:pass


def notify_data_changed(store,owner):
 # Written only after analysis commits; contains no replay or account credentials.
 target=store.root/'plugin-data-revision.json';tmp=target.with_suffix('.part')
 tmp.write_text(json.dumps({'schema':1,'owner_id':owner,'revision':time.time_ns()}),encoding='utf8');tmp.replace(target)


def process_one(store,downloader=None,status=None,priority=None):
 row=store.db.execute("SELECT replay_id,owner_id,room_id,start_time,attempts FROM plugin_requests WHERE status='pending' AND next_try<=? ORDER BY CASE WHEN replay_id=? AND owner_id=? THEN 0 WHEN reason!='history' THEN 1 ELSE 2 END,start_time DESC LIMIT 1",(time.time(),priority[1] if priority else '',priority[0] if priority else 0)).fetchone()
 if row is None:return False
 rid,owner,room,start,attempts=row;stage='cache_check';started=time.perf_counter()
 try:
  exists=store.db.execute('SELECT analysis_version FROM personal_matches WHERE replay_id=? AND owner_id=?',(rid,owner)).fetchone()
  if exists and exists[0]>=personal.VERSION and cards.has_index(store.db,rid,owner) and personal.appearances(store.db,rid,owner) and personal.has_insights(store.db,rid,owner) and replay_view.has_current(store.db,rid,owner):
   with store.db:store.db.execute("UPDATE plugin_requests SET status='complete',error=NULL WHERE replay_id=? AND owner_id=?",(rid,owner))
   return True
  if status:status('analyzing',rid,owner)
  cache=store.root/'replays'/rid;data=None;summary=None
  if cache.exists() and cache.stat().st_size<=replay.MAX_REPLAY_BYTES:
   try:data=cache.read_bytes();summary=replay.parse_replay(data,rid)
   except (ValueError,IndexError):data=summary=None
  if data is None:
   stage='download'
   if status:status('downloading',rid,owner)
   data=(downloader or collector.download)(rid)
   if status:status('analyzing',rid,owner)
   stage='parse';summary=replay.parse_replay(data,rid)
  stage='validate'
  if summary['room_id']!=room or summary['start_time']!=start:raise ValueError('Room/time mismatch')
  if owner not in [p['player_id'] for p in summary['participants']]:raise ValueError('Current account is not a replay participant')
  stage='save_and_analyze';store.owner_id=owner;store.enqueue(rid);store.save(data,summary,True)
  with store.db:store.db.execute("UPDATE plugin_requests SET status='complete',error=NULL WHERE replay_id=? AND owner_id=?",(rid,owner))
  notify_data_changed(store,owner)
  collector.say('Replay saved / frames='+str(summary['frame_count'])+' / elapsed_ms='+str(round((time.perf_counter()-started)*1000)))
 except (OSError,ValueError,IndexError,TypeError,struct.error) as error:
  attempts+=1;delay=(5,15,60,180,600)[min(attempts-1,4)];status='failed' if attempts>=5 else 'pending'
  safe='HTTP '+str(error.code) if isinstance(error,urllib.error.HTTPError) else type(error).__name__
  with store.db:store.db.execute('UPDATE plugin_requests SET status=?,attempts=?,next_try=?,error=? WHERE replay_id=? AND owner_id=?',(status,attempts,time.time()+delay,safe,rid,owner))
  trace=' > '.join(pathlib.Path(f.filename).name+':'+str(f.lineno)+':'+f.name for f in traceback.extract_tb(error.__traceback__)[-6:])
  collector.say('Retry / stage='+stage+' / error='+safe+' / errno='+str(getattr(error,'errno',None))+' / attempt='+str(attempts)+' / wait_seconds='+str(delay)+' / status='+status+' / trace='+trace)
 return True


def refresh_land_layouts(store,state):
 if not state or state.get('owner_verified') is not True:return False
 owner=state.get('owner_id')
 if type(owner) is not int or owner<=0:return False
 path=store.root/'plugin-land-layouts.json'
 try:
  stat=path.stat();stamp=(owner,stat.st_mtime_ns,stat.st_size)
 except OSError:return False
 if getattr(store,'_land_layout_seen',None)==stamp:return False
 store._land_layout_seen=stamp
 grouped={}
 for layout in personal.game_catalog.land_layouts(store.db):grouped.setdefault(layout['map_id'],[]).append(layout)
 changed=False
 for map_id,layouts in grouped.items():
  signature=hashlib.sha256(json.dumps(sorted(layouts,key=lambda v:v['map_data_id']),sort_keys=True).encode()).hexdigest()
  previous=store.db.execute('SELECT signature FROM plugin_land_layout_revisions WHERE owner_id=? AND map_id=?',(owner,map_id)).fetchone()
  if previous and previous[0]==signature:continue
  with store.db:
   # Keep old insights readable until the usual bounded backfill replaces them.
   store.db.execute('UPDATE personal_match_insights SET version=MIN(version,7) WHERE owner_id=? AND replay_id IN (SELECT replay_id FROM personal_matches WHERE owner_id=? AND map_id=?)',(owner,owner,map_id))
   store.db.execute('INSERT OR REPLACE INTO plugin_land_layout_revisions VALUES (?,?,?)',(owner,map_id,signature))
  changed=True
 return changed


def backfill_card_cache(store,state,status=None,batch=None):
 if not state or state.get('owner_verified') is not True:return False
 owner=state.get('owner_id');rows=stale_matches(store,owner)
 available={rid for (rid,) in rows if replay.valid_id(rid) and (store.root/'replays'/rid).is_file()}
 if batch is not None:
  if batch.get('owner')!=owner or not available or not (available & batch.get('remaining',set())):
   batch.clear();batch.update(owner=owner,done=0)
  batch['remaining']=available
  batch['total']=batch['done']+len(available)
 for (rid,) in rows:
  file=store.root/'replays'/rid
  if rid not in available:continue
  if status:
   if batch is None:status('backfill',rid,owner)
   else:status('backfill',rid,owner,(batch['done'],batch['done']+len(available)))
  data=file.read_bytes();summary=replay.parse_replay(data,rid)
  if owner not in [p['player_id'] for p in summary['participants']]:continue
  personal.index(store.db,data,summary,owner)
  if batch is not None:
   batch['done']+=1
   if status:status('backfill',rid,owner,(batch['done'],batch['done']+len(available)-1))
  notify_data_changed(store,owner)
  return True
 return False

def collection_progress(store,state,tracker):
 """One launch-scoped progress batch for downloads and local reanalysis."""
 if not state or state.get('owner_verified') is not True:return None
 owner=state.get('owner_id')
 if type(owner) is not int or owner<=0:return None
 pending={rid for (rid,) in store.db.execute("SELECT replay_id FROM plugin_requests WHERE owner_id=? AND status='pending'",(owner,))}
 rows=stale_matches(store,owner)
 remaining=pending|{rid for (rid,) in rows if (store.root/'replays'/rid).is_file()}
 if tracker.get('owner')!=owner:tracker.clear();tracker.update(owner=owner,items=set())
 if not remaining:
  tracker['items']=set();return None
 tracker['items'].update(remaining)
 return len(tracker['items']-remaining),len(tracker['items'])


def heartbeat(store):
 try:
  state=json.loads((store.root/'plugin-state.json').read_text(encoding='utf-8-sig'))
  if type(state.get('heartbeat')) not in (int,float) or abs(time.time()-state['heartbeat'])>120:return None
  owner=state.get('owner_id')
  if state.get('owner_verified') is not True:return None
  if type(owner) is int and 0<owner<2**63:
   prefs=personal.settings()
   if prefs['player_id']!=owner:personal.save_settings({**prefs,'player_id':owner})
  return state
 except (OSError,ValueError):return None

def requested_replay(store,state):
 if not state or state.get('owner_verified') is not True:return None
 try:
  path=store.root/'plugin-ui-request.json'
  if path.stat().st_size>4096:return None
  q=json.loads(path.read_text(encoding='utf-8-sig'));owner=state['owner_id'];rid=q.get('detail_replay')
  if q.get('owner_id')!=owner or q.get('visible') is not True or q.get('replay_request') is not True or not replay.valid_id(rid) or not 0<=time.time()-q.get('updated_at',0)<=60:return None
  if not store.db.execute('SELECT 1 FROM personal_matches WHERE replay_id=? AND owner_id=?',(rid,owner)).fetchone():return None
  return owner,rid
 except (OSError,ValueError,TypeError):return None

def prioritize_replay(store,state):
 priority=requested_replay(store,state)
 if not priority:return None
 owner,rid=priority
 if personal.has_insights(store.db,rid,owner) and replay_view.has_current(store.db,rid,owner):return priority
 old=store.db.execute('SELECT status FROM plugin_requests WHERE replay_id=? AND owner_id=?',(rid,owner)).fetchone()
 if old and old[0] in ('failed','excluded'):return None
 start,room=divmod(int(rid),1000000)
 with store.db:
  if not old:store.db.execute("INSERT INTO plugin_requests(replay_id,owner_id,room_id,start_time,reason,status) VALUES (?,?,?,?,'history','pending')",(rid,owner,room,start))
  elif old[0]!='pending':store.db.execute("UPDATE plugin_requests SET status='pending',attempts=0,next_try=0,error=NULL WHERE replay_id=? AND owner_id=?",(rid,owner))
 return priority


def publish_ui_if_requested(store,state,last_signature,status=None,analysis_active=False):
 # Completed match reads and existing presentation caches do not need the
 # global aggregation pass, even while the remaining matches are analyzed.
 try:
  info=(store.root/'plugin-ui-request.json').stat();signature=(info.st_mtime_ns,info.st_size)
  if signature!=last_signature:
   # Login/state readiness is transient: only acknowledge an actual response.
   if not state or state.get('owner_verified') is not True:return last_signature
   failed=getattr(store,'_ui_failed_request',None)
   if failed and failed[0]==signature and time.monotonic()<failed[1]:return last_signature
   if overlay.publish(store,state,before_snapshot=(lambda:status('snapshot')) if status else None,**({'defer_aggregation':True} if analysis_active else {})):
    store._ui_failed_request=None;return signature
   store._ui_failed_request=(signature,time.monotonic()+3)
 except OSError:pass
 return last_signature


def warm_until_request(store,state,last_signature,report,stop_event=None):
 # Do not run foreground queries recursively on an open aggregation cursor.
 # Unwind first; already extracted match facts are retained for the next pass.
 def checkpoint():
  if stop_event is not None and stop_event.is_set():raise overlay.UiRequestWaiting
  try:info=(store.root/'plugin-ui-request.json').stat()
  except OSError:return
  signature=(info.st_mtime_ns,info.st_size)
  failed=getattr(store,'_ui_failed_request',None)
  if signature!=last_signature and not (failed and failed[0]==signature and time.monotonic()<failed[1]):
   raise overlay.UiRequestWaiting
 try:
  checkpoint()
  # Finish cheap remaining tabs together rather than sleeping a second
  # between them. Yield back to collection after a long tab.
  deadline=time.monotonic()+0.75
  for _ in range(5):
   if not overlay.warm_ui_cache(store,state,status=report,checkpoint=checkpoint):break
   if time.monotonic()>=deadline:break
   checkpoint()
 except overlay.UiRequestWaiting:
  if stop_event is None or not stop_event.is_set():
   return publish_ui_if_requested(store,state,last_signature,status=report)
 return last_signature

def wait_for_ui(store,state,last_signature,stop_event,report,active):
 # Keep the one-second maintenance delay. Only check the UI request file
 # halfway through it, and count response generation against the same delay.
 def wait(seconds):
  if stop_event is not None:return stop_event.wait(seconds)
  time.sleep(seconds)
  return False
 if not state or not state.get('owner_verified') or getattr(store,'_ui_visible_owner',None)!=state.get('owner_id'):
  wait(1)
  return last_signature
 deadline=time.monotonic()+1
 if wait(0.5):return last_signature
 last_signature=publish_ui_if_requested(store,state,last_signature,status=report,analysis_active=active)
 remaining=deadline-time.monotonic()
 if remaining>0:wait(remaining)
 return last_signature

def run(data_dir,once=False,idle_seconds=180,stop_event=None,parent_pid=None):
 store=collector.Store(data_dir);init(store)
 try:
  with collector.WatchLock(store.root/'plugin-worker.lock'):
   collector.say('Plugin worker started. No packet capture.');last_seen=time.monotonic();last_cleanup=0;last_ui_signature=None
   batch={};progress_batch={}
   while True:
    if stop_event is not None and stop_event.is_set():collector.say('Game process ended; pending requests retained for next launch.');break
    state=heartbeat(store)
    if state:last_seen=time.monotonic()
    def report(phase=None,rid=None,job_owner=None,progress=None):
     # Keep progress visible through downloading, analysis and retry waits.
     # Snapshot aggregation is a separate phase and never shows this hint/bar.
     progress=collection_progress(store,state,progress_batch) if phase!='snapshot' else None
     try:return collection_status.publish(store,state,phase,rid,job_owner,progress)
     except (OSError,sqlite3.Error):return False
    consume_inbox(store);collection_status.consume_retry(store,state);refresh_land_layouts(store,state);queue_missing_reanalysis(store,state);priority=prioritize_replay(store,state);report()
    # Answer prepared views before starting the next synchronous download or
    # analysis. At most the currently running match can delay a new request.
    if store.db.execute("SELECT 1 FROM plugin_requests WHERE status='pending' AND next_try<=? LIMIT 1",(time.time(),)).fetchone():
     last_ui_signature=publish_ui_if_requested(store,state,last_ui_signature,status=report,analysis_active=True)
    active=process_one(store,status=report,priority=priority)
    if not active:
     try:active=backfill_card_cache(store,state,status=report,batch=batch)
     except (OSError,ValueError,IndexError,struct.error):collector.say('Card cache backfill skipped an unreadable replay.')
    if active:last_seen=time.monotonic()
    last_ui_signature=publish_ui_if_requested(store,state,last_ui_signature,status=report,analysis_active=active)
    if not active:
     try:last_ui_signature=warm_until_request(store,state,last_ui_signature,report,stop_event)
     except (OSError,sqlite3.Error):pass
    report()
    if time.monotonic()-last_cleanup>60:
     prefs=personal.settings()
     if prefs['cache_enabled']:personal.cleanup(store.db,store.root,int(prefs['cache_days']))
     status={'heartbeat':int(time.time()),'game_pid':parent_pid,'owner_id':state.get('owner_id',0) if state else 0,'requests':dict(store.db.execute('SELECT status,COUNT(*) FROM plugin_requests GROUP BY status'))}
     target=store.root/'plugin-worker-status.json';tmp=target.with_suffix('.part');tmp.write_text(json.dumps(status,indent=2),encoding='utf8');tmp.replace(target);last_cleanup=time.monotonic()
    if once:break
    pending=store.db.execute("SELECT COUNT(*) FROM plugin_requests WHERE status='pending'").fetchone()[0]
    if not pending and time.monotonic()-last_seen>idle_seconds:collector.say('Game heartbeat ended; worker exiting.');break
    last_ui_signature=wait_for_ui(store,state,last_ui_signature,stop_event,report,active)
 except RuntimeError as error:
  if 'already running' not in str(error):raise
 finally:store.close()

def main():
 ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('--data-dir',type=pathlib.Path,default=paths.data_dir());ap.add_argument('--once',action='store_true');ap.add_argument('--idle-seconds',type=int,default=180);ap.add_argument('--parent-pid',type=int,default=os.getppid());args=ap.parse_args();paths.set_data_dir(args.data_dir);args.data_dir.mkdir(parents=True,exist_ok=True)
 with collector.RotatingLog(args.data_dir/'plugin-worker.log') as log,contextlib.redirect_stdout(log),contextlib.redirect_stderr(log):
  lifetime=None
  try:
   lifetime=ParentLifetime(args.parent_pid).start()
   run(args.data_dir,args.once,args.idle_seconds,lifetime.stopping,args.parent_pid)
  except Exception as error:collector.say('WORKER STOPPED: '+type(error).__name__);raise
  finally:
   if lifetime is not None:lifetime.close()
if __name__=='__main__':main()
