This file is review instruction of this project.

# GENERAL
1. Remaining tasks at ToDos.txt file should be consolidated according to new tasks
2. Change update embeddings confirm pop-up design. If ui ux pro max skill's any different ideas, present instead of below list. If not, implement below list.
   Add "Your info will be synced" text
   Change confirm button color to 
   Add close icon button to right left side
   Add big red i icon with round border over title
3. Give new template examples using ui ux pro max skill and implement my choice.
4. Add Requests toggle to Settings under other contents. It should be like History toggle at flashcard component
5. Request toggle should be loaded closed
6. Settings table should be added. 
  Id: Guid, primary_key
  Code: text
  Value: text


# NOTION
1. Notion icon button should be added inside of Request toggle
2. i icon button should be at right side of Notion button.
   When user hovers it, tooltip should be opened and it should say "Connect Notion pages"
3. When user click to Notion button, app should send authorization request to user's Notion account.
4. Warn me, if there is a need to change RAG workflow. We will optimize performance and process time according to previous experiences and logs.

# GOOGLE DRIVE
1. Google Drive icon button should be added inside of Request toggle
2. i icon button should be at right side of Notion button.
   When user hovers it, tooltip should be opened and it should say "Connect Google Drive images"
3. When user click to Google Drive button, app should send authorization request to user's Notion account.
   Related info like user's key should be added to Settings table.
4. Warn me, if there is a need to change RAG workflow.We will optimize performance and process time according to previous experiences and logs.


# LETTERBOXD
1. letterboxd icon button should be added inside of Request toggle
2. i icon button should be at right side of Notion button.
   When user hovers it, tooltip should be opened and it should say "Upload your liked movies"
3. When user click to Google Drive button, pop-up should be opened. Pop-up should contains a presentation and upload button. 
4. Presentation should show flow of how to export user's letterboxd data. First shows Settings buttons location as screenshot, second shows Data tabs location as screenshot, last one shows export buttons location as screenshot.
5. Upload button should only accept csv file with Date,Name and Year columns.
6. Warn me, if there is a need to change RAG workflow. We will optimize performance and process time according to previous experiences and logs.


# SPOTIFY
1. Spotify icon button should be added inside of Request toggle
2. i icon button should be at right side of Notion button.
   When user hovers it, tooltip should be opened and it should say "Connect your Spotify list"
3. When user click to Spotify button, pop-up should be opened.
4. Pop-up should contains link textbox and save button with icon.
5. When user clicks to save button user's playlist should be added to Settings table.
6. to reach user's playlist content, use Spotify Developer's Client ID and Secret values. When you ask, i will get them.
7. Warn me, if there is a need to change RAG workflow.We will optimize performance and process time according to previous experiences and logs.