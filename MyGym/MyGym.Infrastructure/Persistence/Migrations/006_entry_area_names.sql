CREATE TABLE gym_entry_area_names (
  gym TEXT NOT NULL REFERENCES gyms(id),
  area INTEGER NOT NULL CHECK(area IN (1,2,4,8,16)),
  name TEXT NOT NULL CHECK(length(trim(name)) BETWEEN 1 AND 80),
  PRIMARY KEY(gym,area)
);
