ALTER TABLE gyms ADD COLUMN weekly_opening_hours TEXT
  CHECK(weekly_opening_hours IS NULL OR json_type(weekly_opening_hours) = 'array');
