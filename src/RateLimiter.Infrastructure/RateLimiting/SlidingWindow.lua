-- Sliding log: one sorted set per key, score = attempt time in microseconds (Redis TIME).
-- KEYS[1] log key; ARGV[1] limit; ARGV[2] window in microseconds; ARGV[3] unique member.
-- Returns {allowed (1/0), remaining, retry_after_ms}.
local limit = tonumber(ARGV[1])
local window = tonumber(ARGV[2])

local time = redis.call('TIME')
local now = tonumber(time[1]) * 1000000 + tonumber(time[2])

redis.call('ZREMRANGEBYSCORE', KEYS[1], '-inf', now - window)
local count = redis.call('ZCARD', KEYS[1])

if count < limit then
  redis.call('ZADD', KEYS[1], now, ARGV[3])
  redis.call('PEXPIRE', KEYS[1], math.ceil(window / 1000))
  return {1, limit - count - 1, 0}
end

-- Rejected attempts are not recorded; the next slot frees when the oldest entry leaves the window.
local oldest = redis.call('ZRANGE', KEYS[1], 0, 0, 'WITHSCORES')
return {0, 0, math.ceil((tonumber(oldest[2]) + window - now) / 1000)}
