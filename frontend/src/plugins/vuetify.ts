import 'vuetify/styles'
import { createVuetify } from 'vuetify'
import { aliases, mdi } from 'vuetify/iconsets/mdi-svg'

// Icons are SVG paths from @mdi/js: the bundle holds only the icons the code uses, with no icon font.
export default createVuetify({
  icons: { defaultSet: 'mdi', aliases, sets: { mdi } },
})
