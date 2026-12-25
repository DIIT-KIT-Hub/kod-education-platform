-- Turns the events of the cabinet (CLEF) and the lines of the stack's other containers into the fields of the indexes
-- odc-logs-app-* and odc-logs-infra-* (deploy/stack/opensearch/templates), and masks what must not reach OpenSearch even
-- when somebody wrote it into the log by mistake: e-mail addresses and the codes of printed copies.
--
-- Every function works in time proportional to the text: whoever writes a long line must not stop the log.

-- The largest text kept: a property is one term of the index, which takes at most 32766 bytes.
local MAX_PROPERTY = 8000
local MAX_TEXT = 65536
local MAX_DEPTH = 8

local MASK = "***"

-- The properties of the request's line that are fields of the index: the type each must have.
local NAMED = {
    RequestMethod = "string",
    RequestPath = "string",
    StatusCode = "number",
    Elapsed = "number",
    Handler = "string",
    ErrorCode = "string",
    DbCommands = "number",
    DbMilliseconds = "number",
    Route = "string",
    Organization = "string",
    UserId = "string",
    ClientIp = "string",
}

-- The containers whose console is kept.
local INFRASTRUCTURE = { proxy = true, rabbitmq = true, valkey = true, clamd = true }

-- The bytes of an address before and after its @; letters of other scripts are bytes from 128 up.
local LOCAL_PART, DOMAIN = {}, {}
for byte = 0, 255 do
    local letter = (byte >= 48 and byte <= 57) or (byte >= 65 and byte <= 90) or (byte >= 97 and byte <= 122) or byte >= 128
    LOCAL_PART[byte] = letter or string.find("._+-%!#$*~^", string.char(byte), 1, true) ~= nil
    DOMAIN[byte] = letter or byte == 45 or byte == 46
end

-- The bytes that end a code in an address.
local ENDS_CODE = {}
for byte = 0, 32 do
    ENDS_CODE[byte] = true
end
for _, character in ipairs({ '"', "'", "<", ">", "/", "?", "#", "&", "(", ")", "[", "]", "{", "}", ",", ";", "\\", "|" }) do
    ENDS_CODE[string.byte(character)] = true
end

-- What stands before the code of a printed copy, in lower case, plain and percent-encoded.
local BEFORE_CODE = { "/verify/", "/verification/", "%2fverify%2f", "%2fverification%2f" }

local function mask_addresses(text)
    local plain = string.find(text, "@", 1, true)
    local encoded = string.find(text, "%40", 1, true)
    if not plain and not encoded then
        return text
    end

    local length = #text
    local parts = {}
    local copied = 1
    local at = 1
    while plain or encoded do
        local sign, width
        if plain and (not encoded or plain < encoded) then
            sign, width = plain, 1
        else
            sign, width = encoded, 3
        end

        local left = sign
        while left > at and LOCAL_PART[string.byte(text, left - 1)] do
            left = left - 1
        end

        local right = sign + width
        while right <= length and DOMAIN[string.byte(text, right)] do
            right = right + 1
        end

        local last = right - 1
        while last >= sign + width and (string.byte(text, last) == 46 or string.byte(text, last) == 45) do
            last = last - 1
        end

        -- Looked for in the domain alone: a search to the end of the text at every sign would take quadratic time.
        local dot = string.find(string.sub(text, sign + width, last), ".", 2, true)
        if left < sign and dot then
            parts[#parts + 1] = string.sub(text, copied, left - 1)
            parts[#parts + 1] = MASK
            copied = last + 1
            at = last + 1
        else
            at = sign + width
        end

        if plain and plain < at then
            plain = string.find(text, "@", at, true)
        end
        if encoded and encoded < at then
            encoded = string.find(text, "%40", at, true)
        end
    end

    parts[#parts + 1] = string.sub(text, copied)
    return table.concat(parts)
end

local function mask_codes_after(text, marker)
    local lower = string.lower(text)
    local found, last = string.find(lower, marker, 1, true)
    if not found then
        return text
    end

    local length = #text
    local parts = {}
    local copied = 1
    while found do
        local first = last + 1
        while first <= length and string.byte(text, first) == 47 do
            first = first + 1
        end

        local after = first
        while after <= length and not ENDS_CODE[string.byte(text, after)] do
            after = after + 1
        end

        if after > first then
            parts[#parts + 1] = string.sub(text, copied, first - 1)
            parts[#parts + 1] = MASK
            copied = after
        end

        -- The slash that ends this code may begin the next marker.
        found, last = string.find(lower, marker, after, true)
    end

    parts[#parts + 1] = string.sub(text, copied)
    return table.concat(parts)
end

local function mask(text)
    for _, marker in ipairs(BEFORE_CODE) do
        text = mask_codes_after(text, marker)
    end
    return mask_addresses(text)
end

-- Cuts a text to a number of bytes, never inside a character.
local function cut(text, limit)
    if #text <= limit then
        return text
    end

    local last = limit
    while last > 0 do
        local following = string.byte(text, last + 1)
        if following < 128 or following >= 192 then
            break
        end
        last = last - 1
    end
    return string.sub(text, 1, last) .. "…"
end

local function clean(value, limit)
    return cut(mask(value), limit)
end

-- Masks every text of a property, whatever it holds. Assigning a key that exists is allowed during the walk.
local function clean_property(value, depth)
    local kind = type(value)
    if kind == "string" then
        return clean(value, MAX_PROPERTY)
    end
    if kind ~= "table" then
        return value
    end
    if depth >= MAX_DEPTH then
        return "…"
    end
    for key, item in pairs(value) do
        value[key] = clean_property(item, depth + 1)
    end
    return value
end

local function text_of(value, limit)
    if type(value) == "string" then
        return clean(value, limit)
    end
    return nil
end

-- An event of a file of the cabinet. The process is named by the folder the file lies in, never by the event.
function app_event(tag, timestamp, record)
    local event = {
        service = string.match(tag, "^app%.([a-z]+)$"),
        -- CLEF leaves the level of an ordinary event out.
        level = text_of(record["@l"], 32) or "Information",
        message = text_of(record["@m"], MAX_TEXT),
        message_template = text_of(record["@mt"], MAX_PROPERTY),
        exception = text_of(record["@x"], MAX_TEXT),
        trace_id = text_of(record["@tr"], 64),
        span_id = text_of(record["@sp"], 64),
    }

    local properties = {}
    local any = false
    for name, value in pairs(record) do
        if name == "log" and event.message == nil then
            -- A line that is no JSON, cut off by a crash.
            event.message = text_of(value, MAX_TEXT)
        elseif name == "Service" or name == "@t" or name == "@m" or name == "@mt" or name == "@l" or name == "@x" or name == "@tr" or name == "@sp" then
            -- Taken above.
        elseif NAMED[name] == type(value) then
            event[name] = clean_property(value, 1)
        else
            properties[name] = clean_property(value, 1)
            any = true
        end
    end

    if any then
        event.properties = properties
    end
    return 2, timestamp, event
end

-- A line of another container's console, from the log driver of Docker.
function infra_event(tag, timestamp, record)
    local service = string.match(tag, "^infra%.([a-z]+)$")
    if not service or not INFRASTRUCTURE[service] then
        return -1, timestamp, record
    end

    -- The error log of nginx holds whole request lines with their parameters.
    if service == "proxy" and record.source ~= "stdout" then
        return -1, timestamp, record
    end

    local event = { service = service, source = text_of(record.source, 16) }
    if service ~= "proxy" then
        event.message = text_of(record.log, MAX_TEXT)
        return 2, timestamp, event
    end

    if type(record.path) ~= "string" or type(record.method) ~= "string" then
        -- No line of the format odc_json: the start of nginx, or another format, which may hold what is not masked.
        return -1, timestamp, record
    end

    event.RequestMethod = clean(record.method, 32)
    event.RequestPath = clean(record.path, MAX_PROPERTY)
    event.StatusCode = tonumber(record.status)
    event.ClientIp = text_of(record.client, 64)
    event.UserAgent = text_of(record.agent, 1024)
    event.bytes = tonumber(record.bytes)
    local seconds = tonumber(record.seconds)
    if seconds then
        event.Elapsed = seconds * 1000
    end
    event.message = event.RequestMethod .. " " .. event.RequestPath .. " " .. tostring(record.status)
    return 2, timestamp, event
end
