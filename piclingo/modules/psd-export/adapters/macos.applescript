-- [Pending macOS hardware verification] Handles Apple Events transport only; shared business logic lives in ExtendScript.
-- Arguments: absolute application path, JavaScript source text, timeout seconds, retry count, retry delay seconds.
on quoteText(value)
    set escaped to ""
    repeat with characterValue in characters of value
        set c to characterValue as text
        if c is "\\" or c is "\"" then set escaped to escaped & "\\"
        set escaped to escaped & c
    end repeat
    return "\"" & escaped & "\""
end quoteText

on run argv
    set applicationPath to item 1 of argv
    set javascriptText to item 2 of argv
    set timeoutSeconds to (item 3 of argv) as integer
    set retryCount to (item 4 of argv) as integer
    set waitSeconds to (item 5 of argv) as integer
    -- Dynamically compile against the target Photoshop dictionary to avoid binding to a different installed version.
    set sourceText to "with timeout of " & timeoutSeconds & " seconds" & linefeed & ¬
        "tell application " & my quoteText(applicationPath) & linefeed & ¬
        "do javascript " & my quoteText(javascriptText) & linefeed & ¬
        "end tell" & linefeed & "end timeout"
    repeat with attempt from 0 to retryCount
        try
            return run script sourceText
        on error errorText number errorNumber
            -- -1743 means permission denied; -1712 timeout may still be running. Never blindly retry either.
            if errorNumber is -1743 then
                error "Automation permission denied (-1743). Open System Settings -> Privacy & Security -> Automation, allow the host app to control Adobe Photoshop, and try again. Original error: " & errorText number errorNumber
            end if
            if errorNumber is -1712 then
                error "Photoshop invocation timed out (-1712); a modal dialog or busy operation may be active. The task may still be running; inspect Photoshop and run logs before retrying. Original error: " & errorText number errorNumber
            end if
            -- Retry only when the Apple Event was explicitly unhandled or rejected.
            if errorNumber is -1708 and attempt < retryCount then
                delay waitSeconds
            else
                error "macOS bridge step failed with AppleEvent error " & errorNumber & ": " & errorText number errorNumber
            end if
        end try
    end repeat
end run
