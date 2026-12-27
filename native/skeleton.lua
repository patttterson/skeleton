local ffi = require("ffi")
ffi.cdef [[ void* ShellExecuteA(void* hwnd, const char* op, const char* file, const char* params, const char* dir, int show); ]]
local shell32 = ffi.load("shell32")

local function stop()
    os.execute("taskkill /IM skeleton.exe /F >nul 2>&1")
end

function script_description()
    return "Starts skeleton.exe when OBS opens and closes it when OBS exits. Reload the script after changing settings."
end

function script_properties()
    local p = obslua.obs_properties_create()
    obslua.obs_properties_add_path(p, "exe", "skeleton.exe", obslua.OBS_PATH_FILE, "skeleton.exe (*.exe)", nil)
    obslua.obs_properties_add_text(p, "url", "URL", obslua.OBS_TEXT_DEFAULT)
    return p
end

function script_load(settings)
    local exe = obslua.obs_data_get_string(settings, "exe")
    local url = obslua.obs_data_get_string(settings, "url")
    if exe ~= "" and url ~= "" then
        stop()
        url = url:gsub("[\128-\255]", function(c) return ("%%%02X"):format(c:byte()) end)
        shell32.ShellExecuteA(nil, "open", exe, '"' .. url .. '"', nil, 0)
    end
end

function script_unload()
    stop()
end
