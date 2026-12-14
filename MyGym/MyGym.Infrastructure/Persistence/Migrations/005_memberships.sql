CREATE TABLE grants_with_entry_permissions (
  gym TEXT NOT NULL REFERENCES gyms(id),
  user_id TEXT NOT NULL REFERENCES users(id),
  permissions INTEGER NOT NULL CHECK(permissions BETWEEN 1 AND 2047),
  PRIMARY KEY(gym,user_id)
);
INSERT INTO grants_with_entry_permissions(gym,user_id,permissions) SELECT gym,user_id,permissions FROM grants;
DROP TABLE grants;
ALTER TABLE grants_with_entry_permissions RENAME TO grants;

CREATE TABLE membership_products (
  id TEXT NOT NULL PRIMARY KEY,
  gym TEXT NOT NULL REFERENCES gyms(id),
  code TEXT NOT NULL COLLATE NOCASE,
  name TEXT NOT NULL,
  kind INTEGER NOT NULL CHECK(kind IN (0,1)),
  areas INTEGER NOT NULL CHECK(areas BETWEEN 1 AND 31),
  price_cents INTEGER NOT NULL CHECK(price_cents>=0),
  duration INTEGER NOT NULL CHECK(duration>0),
  term_unit INTEGER NOT NULL CHECK(term_unit IN (0,1)),
  entries INTEGER CHECK(entries>0),
  discounted INTEGER NOT NULL CHECK(discounted IN (0,1)),
  enabled INTEGER NOT NULL CHECK(enabled IN (0,1)),
  UNIQUE(gym,code),
  CHECK((kind=0 AND entries IS NULL) OR (kind=1 AND entries IS NOT NULL))
);

ALTER TABLE entitlements ADD COLUMN product TEXT REFERENCES membership_products(id);
ALTER TABLE entitlements ADD COLUMN areas INTEGER NOT NULL DEFAULT 1 CHECK(areas BETWEEN 1 AND 31);
ALTER TABLE entitlements ADD COLUMN price_cents INTEGER CHECK(price_cents>=0);

CREATE TABLE membership_issues (
  gym TEXT NOT NULL REFERENCES gyms(id),
  operation TEXT NOT NULL,
  entitlement TEXT NOT NULL UNIQUE REFERENCES entitlements(id),
  actor TEXT NOT NULL REFERENCES users(id),
  issued INTEGER NOT NULL,
  discount_confirmed INTEGER NOT NULL CHECK(discount_confirmed IN (0,1)),
  request_hash TEXT NOT NULL,
  PRIMARY KEY(gym,operation)
);
CREATE TABLE membership_revocations (
  entitlement TEXT NOT NULL PRIMARY KEY REFERENCES entitlements(id),
  actor TEXT NOT NULL REFERENCES users(id),
  revoked INTEGER NOT NULL,
  reason TEXT NOT NULL
);

CREATE TABLE entry_partner_offers (
  gym TEXT NOT NULL REFERENCES gyms(id),
  partner INTEGER NOT NULL CHECK(partner IN (1,2)),
  venue_ref TEXT NOT NULL,
  areas INTEGER NOT NULL CHECK(areas BETWEEN 1 AND 31),
  formats INTEGER NOT NULL CHECK(formats BETWEEN 1 AND 3),
  enabled INTEGER NOT NULL CHECK(enabled IN (0,1)),
  PRIMARY KEY(gym,partner),
  CHECK(partner<>2 OR formats=1)
);

ALTER TABLE visits ADD COLUMN area INTEGER CHECK(area IN (1,2,4,8,16));
ALTER TABLE visits ADD COLUMN entry_actor TEXT REFERENCES users(id);

CREATE TABLE partner_entries (
  visit TEXT NOT NULL PRIMARY KEY REFERENCES visits(id),
  gym TEXT NOT NULL REFERENCES gyms(id),
  user_id TEXT NOT NULL REFERENCES users(id),
  partner INTEGER NOT NULL CHECK(partner IN (1,2)),
  venue_ref TEXT NOT NULL,
  local_day TEXT NOT NULL,
  format INTEGER NOT NULL CHECK(format IN (1,2)),
  receipt_ref TEXT,
  simulated INTEGER NOT NULL CHECK(simulated IN (0,1)),
  UNIQUE(partner,user_id,local_day,simulated),
  UNIQUE(partner,gym,receipt_ref),
  UNIQUE(partner,venue_ref,receipt_ref)
);

CREATE TABLE visit_exit_passes (
  id TEXT NOT NULL PRIMARY KEY,
  visit TEXT NOT NULL REFERENCES visits(id),
  expires INTEGER NOT NULL,
  used INTEGER NOT NULL DEFAULT 0 CHECK(used IN (0,1))
);
CREATE INDEX visit_exit_passes_visit ON visit_exit_passes(visit,expires);
