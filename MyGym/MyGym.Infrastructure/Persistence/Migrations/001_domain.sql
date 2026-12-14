CREATE TABLE metadata(key TEXT PRIMARY KEY, value TEXT NOT NULL);
CREATE TABLE users(id TEXT PRIMARY KEY, email TEXT NOT NULL UNIQUE COLLATE NOCASE,
  name TEXT NOT NULL, salt BLOB, digest BLOB, verified INTEGER NOT NULL CHECK(verified IN (0,1)));
CREATE TABLE auth_identities(provider INTEGER NOT NULL, subject TEXT NOT NULL,
  user_id TEXT NOT NULL REFERENCES users(id), PRIMARY KEY(provider,subject));
CREATE TABLE auth_codes(digest TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id),
  kind TEXT NOT NULL, expires INTEGER NOT NULL);
CREATE TABLE session(slot INTEGER PRIMARY KEY CHECK(slot=1), user_id TEXT NOT NULL REFERENCES users(id), provider INTEGER NOT NULL);
CREATE TABLE gyms(id TEXT PRIMARY KEY, name TEXT NOT NULL, zone TEXT NOT NULL, address TEXT NOT NULL,
  icon TEXT NOT NULL, approval INTEGER NOT NULL CHECK(approval IN (0,1)));
CREATE TABLE gym_access(gym TEXT NOT NULL REFERENCES gyms(id), user_id TEXT NOT NULL REFERENCES users(id),
  status INTEGER NOT NULL CHECK(status BETWEEN 1 AND 4), PRIMARY KEY(gym,user_id));
CREATE TABLE active_gym(user_id TEXT PRIMARY KEY REFERENCES users(id), gym TEXT NOT NULL REFERENCES gyms(id),
  version INTEGER NOT NULL DEFAULT 1);
CREATE TABLE grants(gym TEXT NOT NULL REFERENCES gyms(id), user_id TEXT NOT NULL REFERENCES users(id),
  permissions INTEGER NOT NULL CHECK(permissions BETWEEN 1 AND 511), PRIMARY KEY(gym,user_id));
CREATE TABLE gym_favorites(user_id TEXT NOT NULL REFERENCES users(id), gym TEXT NOT NULL REFERENCES gyms(id),
  PRIMARY KEY(user_id,gym));
CREATE TABLE themes(gym TEXT PRIMARY KEY REFERENCES gyms(id), version INTEGER NOT NULL, body TEXT NOT NULL);
CREATE TABLE coaches(id TEXT PRIMARY KEY, trainer TEXT NOT NULL REFERENCES users(id),
  client TEXT NOT NULL REFERENCES users(id), gym TEXT NOT NULL REFERENCES gyms(id),
  started INTEGER NOT NULL, ended INTEGER, ended_by TEXT REFERENCES users(id), CHECK(trainer<>client));
CREATE UNIQUE INDEX one_active_coach ON coaches(client) WHERE ended IS NULL;

CREATE TABLE member_records(id TEXT PRIMARY KEY, gym TEXT NOT NULL REFERENCES gyms(id),
  number TEXT NOT NULL, name TEXT NOT NULL, user_id TEXT REFERENCES users(id), UNIQUE(gym,number), UNIQUE(gym,user_id));
CREATE TABLE entitlements(id TEXT PRIMARY KEY, member TEXT NOT NULL REFERENCES member_records(id),
  name TEXT NOT NULL, kind INTEGER NOT NULL CHECK(kind BETWEEN 0 AND 2), valid_from INTEGER NOT NULL,
  valid_until INTEGER NOT NULL CHECK(valid_until>valid_from), enabled INTEGER NOT NULL,
  initial INTEGER CHECK(initial>=0), CHECK((kind=1 AND initial IS NOT NULL) OR (kind<>1 AND initial IS NULL)));
CREATE TABLE entry_passes(id TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id),
  gym TEXT NOT NULL REFERENCES gyms(id), entitlement TEXT NOT NULL REFERENCES entitlements(id), expires INTEGER NOT NULL);
CREATE TABLE visits(id TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id), gym TEXT NOT NULL REFERENCES gyms(id),
  pass TEXT UNIQUE REFERENCES entry_passes(id), entry INTEGER NOT NULL, exit INTEGER CHECK(exit>=entry),
  closed INTEGER CHECK(closed>=entry), source INTEGER NOT NULL CHECK(source BETWEEN 0 AND 4),
  version INTEGER NOT NULL DEFAULT 1);
CREATE UNIQUE INDEX open_visit ON visits(user_id,gym) WHERE closed IS NULL;
CREATE INDEX visit_list ON visits(user_id,gym,entry);
CREATE TABLE entry_events(source TEXT NOT NULL, id TEXT NOT NULL, request_hash TEXT NOT NULL,
  visit TEXT NOT NULL REFERENCES visits(id), PRIMARY KEY(source,id));
CREATE TABLE ledger(id TEXT PRIMARY KEY, entitlement TEXT NOT NULL REFERENCES entitlements(id),
  delta INTEGER NOT NULL CHECK(delta<>0), event TEXT NOT NULL UNIQUE, timestamp INTEGER NOT NULL, reason TEXT NOT NULL);
CREATE TABLE visit_revisions(visit TEXT NOT NULL REFERENCES visits(id), version INTEGER NOT NULL,
  actor TEXT REFERENCES users(id), previous_exit INTEGER, new_exit INTEGER, timestamp INTEGER NOT NULL,
  reason TEXT NOT NULL, PRIMARY KEY(visit,version));

CREATE TABLE slots(id TEXT PRIMARY KEY, gym TEXT NOT NULL REFERENCES gyms(id), name TEXT NOT NULL,
  kind INTEGER NOT NULL CHECK(kind IN (0,1)), start INTEGER NOT NULL, end INTEGER NOT NULL CHECK(end>start),
  deadline INTEGER NOT NULL CHECK(deadline<=start), trainer TEXT REFERENCES users(id),
  capacity INTEGER NOT NULL CHECK(capacity>0), threshold INTEGER NOT NULL CHECK(threshold>0),
  version INTEGER NOT NULL DEFAULT 1, cancelled INTEGER NOT NULL DEFAULT 0);
CREATE INDEX slot_list ON slots(gym,start);
CREATE TABLE bookings(id TEXT PRIMARY KEY, slot TEXT NOT NULL REFERENCES slots(id),
  user_id TEXT NOT NULL REFERENCES users(id), status INTEGER NOT NULL CHECK(status BETWEEN 0 AND 4),
  kind INTEGER NOT NULL CHECK(kind IN (0,1)), reasons INTEGER NOT NULL CHECK(reasons BETWEEN 0 AND 3),
  attendance INTEGER NOT NULL DEFAULT 0 CHECK(attendance BETWEEN 0 AND 2), holds INTEGER NOT NULL CHECK(holds IN (0,1)),
  rescheduled INTEGER NOT NULL DEFAULT 0, version INTEGER NOT NULL DEFAULT 1,
  CHECK(holds=0 OR status=1 OR status=0 AND kind=0));
CREATE UNIQUE INDEX active_booking ON bookings(slot,user_id) WHERE status IN(0,1);
CREATE TABLE penalties(booking TEXT PRIMARY KEY REFERENCES bookings(id), counted INTEGER NOT NULL, reason TEXT NOT NULL);
CREATE TABLE booking_audit(booking TEXT NOT NULL REFERENCES bookings(id), version INTEGER NOT NULL, actor TEXT NOT NULL REFERENCES users(id),
  time INTEGER NOT NULL, action TEXT NOT NULL, PRIMARY KEY(booking,version));

CREATE TABLE exercises(id TEXT PRIMARY KEY, source TEXT UNIQUE, name TEXT NOT NULL, muscle TEXT NOT NULL,
  movement TEXT NOT NULL, owner TEXT REFERENCES users(id), body TEXT NOT NULL);
CREATE TABLE equipment(id TEXT PRIMARY KEY, gym TEXT NOT NULL REFERENCES gyms(id), name TEXT NOT NULL,
  kind TEXT NOT NULL, unit INTEGER NOT NULL CHECK(unit IN(0,1,2)), settings TEXT NOT NULL,
  archived INTEGER NOT NULL DEFAULT 0, version INTEGER NOT NULL DEFAULT 1);
CREATE TABLE options(id TEXT PRIMARY KEY, gym TEXT NOT NULL REFERENCES gyms(id), exercise TEXT NOT NULL REFERENCES exercises(id),
  signature TEXT NOT NULL, verified INTEGER NOT NULL CHECK(verified IN (0,1)), UNIQUE(gym,exercise,signature));
CREATE TABLE components(option_id TEXT NOT NULL REFERENCES options(id), equipment TEXT NOT NULL REFERENCES equipment(id),
  position INTEGER NOT NULL, PRIMARY KEY(option_id,equipment), UNIQUE(option_id,position));
CREATE TABLE gym_selection(gym TEXT NOT NULL REFERENCES gyms(id), exercise TEXT NOT NULL REFERENCES exercises(id),
  PRIMARY KEY(gym,exercise));
CREATE TABLE exercise_favorites(user_id TEXT NOT NULL REFERENCES users(id), exercise TEXT NOT NULL REFERENCES exercises(id),
  PRIMARY KEY(user_id,exercise));

CREATE TABLE plans(id TEXT PRIMARY KEY, owner TEXT NOT NULL REFERENCES users(id), author TEXT NOT NULL REFERENCES users(id),
  archived INTEGER NOT NULL DEFAULT 0, source TEXT REFERENCES plan_versions(id), version INTEGER NOT NULL DEFAULT 1);
CREATE TABLE plan_versions(id TEXT PRIMARY KEY, plan_id TEXT NOT NULL REFERENCES plans(id),
  version INTEGER NOT NULL, body TEXT NOT NULL, UNIQUE(plan_id,version));
CREATE TABLE plan_assignments(id TEXT PRIMARY KEY, coach TEXT NOT NULL REFERENCES coaches(id),
  trainer TEXT NOT NULL REFERENCES users(id), client TEXT NOT NULL REFERENCES users(id),
  plan_id TEXT NOT NULL REFERENCES plans(id), version_id TEXT NOT NULL REFERENCES plan_versions(id),
  personal_copy TEXT REFERENCES plans(id), UNIQUE(client,plan_id));

CREATE TABLE drafts(id TEXT PRIMARY KEY, actor TEXT NOT NULL, owner TEXT NOT NULL,
  revision INTEGER NOT NULL, body TEXT NOT NULL, UNIQUE(actor,owner));
CREATE TABLE workouts(id TEXT PRIMARY KEY, actor TEXT NOT NULL REFERENCES users(id),
  owner TEXT NOT NULL REFERENCES users(id), gym TEXT NOT NULL REFERENCES gyms(id),
  day TEXT NOT NULL, start INTEGER, version INTEGER NOT NULL, body TEXT NOT NULL);
CREATE INDEX workout_history ON workouts(owner,day DESC,start DESC,id);
CREATE TABLE workout_sets(workout TEXT NOT NULL REFERENCES workouts(id), set_id TEXT NOT NULL,
  exercise TEXT NOT NULL, option_id TEXT NOT NULL, PRIMARY KEY(workout,set_id));
CREATE INDEX workout_exercise ON workout_sets(exercise,option_id,workout);
CREATE TABLE workout_audit(workout TEXT NOT NULL REFERENCES workouts(id), version INTEGER NOT NULL,
  actor TEXT NOT NULL REFERENCES users(id), reason TEXT NOT NULL, timestamp INTEGER NOT NULL,
  before_body TEXT NOT NULL, PRIMARY KEY(workout,version));
CREATE TABLE exercise_notes(owner TEXT NOT NULL REFERENCES users(id), exercise TEXT NOT NULL,
  option_id TEXT NOT NULL, note TEXT NOT NULL, PRIMARY KEY(owner,exercise,option_id));
CREATE TABLE receipts(actor TEXT NOT NULL REFERENCES users(id), id TEXT NOT NULL,
  hash TEXT NOT NULL, kind TEXT NOT NULL, body TEXT NOT NULL, PRIMARY KEY(actor,id));

CREATE TABLE inbox(id TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id), kind TEXT NOT NULL,
  title TEXT NOT NULL, body TEXT NOT NULL, gym TEXT REFERENCES gyms(id), target TEXT,
  created INTEGER NOT NULL, read INTEGER NOT NULL DEFAULT 0);
CREATE INDEX inbox_order ON inbox(user_id,created DESC);
CREATE TABLE notification_prefs(user_id TEXT PRIMARY KEY REFERENCES users(id), push INTEGER NOT NULL, email INTEGER NOT NULL);
CREATE TABLE delivery_attempts(message TEXT NOT NULL REFERENCES inbox(id), channel TEXT NOT NULL,
  result TEXT NOT NULL, timestamp INTEGER NOT NULL, PRIMARY KEY(message,channel));
