# The web version (#83): nginx and the files of a Unity web build. release.yml puts the build into the folder "site" beside this file.
FROM nginx:1.30.9-alpine
# The image fills in ${PORT} when it starts. Railway sets it.
ENV PORT=8080
COPY nginx.conf.template /etc/nginx/templates/default.conf.template
COPY account /usr/share/nginx/account
COPY site /usr/share/nginx/html
